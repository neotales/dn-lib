using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Neotales.Oci.Distribution
{
    /// <summary>A digest-verified in-toto statement associated with an image manifest. This is content inspection, not signature verification or a trust decision.</summary>
    /// <param name="SubjectDigest">The image manifest digest referenced by the attestation manifest.</param>
    /// <param name="ManifestDigest">The attestation manifest digest.</param>
    /// <param name="BlobDigest">The statement blob digest.</param>
    /// <param name="PredicateType">The in-toto predicate type URI.</param>
    /// <param name="Statement">Lossless statement JSON, retained independently of parser lifetime.</param>
    public sealed record OciImageAttestation(string SubjectDigest, string ManifestDigest, string BlobDigest, string PredicateType, JsonElement Statement);

    /// <summary>OCI Distribution transport and content-addressed image inspection.</summary>
    public sealed partial class OciDistributionClient
    {
        private const string AttestationArtifactType = "application/vnd.docker.attestation.manifest.v1+json";

        private const string StatementMediaType = "application/vnd.in-toto+json";

        private const string DockerIndexMediaType = "application/vnd.docker.distribution.manifest.list.v2+json";

        private const string DockerManifestMediaType = "application/vnd.docker.distribution.manifest.v2+json";

        private const long ManifestLimit = 8 * 1024 * 1024;

        private const long StatementLimit = 80 * 1024 * 1024;

        /// <summary>Inspects BuildKit attestation manifests in an image index, or OCI referrers of a direct image manifest reference.</summary>
        /// <remarks>Reads only manifests and in-toto statement blobs, never runnable image layers. SHA-256 digests, descriptor sizes, and association metadata are checked; signatures and predicate claims are not authenticated. Unknown layer media types are ignored. Reads are bounded to 256 descriptors per index/page, 32 referrer pages, 256 returned statements, and 128 MiB total, further restricted by MaxResponseBytes. An unavailable referrers API falls back to the OCI-defined sha256-digest tag. If both are unavailable, the error is propagated rather than reported as an empty result.</remarks>
        /// <param name="repository">The canonical lowercase repository path.</param>
        /// <param name="reference">An image tag or SHA-256 manifest/index digest. A requested digest is verified even without a registry digest header.</param>
        /// <param name="cancellationToken">Cancels all registry requests and body reads.</param>
        /// <returns>Statements in index/manifest layer order, with duplicate attestation manifests read once. An index without attestations or an empty referrers index returns an empty list.</returns>
        public async Task<IReadOnlyList<OciImageAttestation>> GetImageAttestationsAsync(string repository, string reference, CancellationToken cancellationToken = default)
        {
            try
            {
                var root = await this.GetManifestCoreAsync(repository, reference, [OciImageIndexBuilder.MediaType, DockerIndexMediaType, OciImageIndexBuilder.ImageManifestMediaType, DockerManifestMediaType], ManifestLimit, cancellationToken).ConfigureAwait(false);
                if (reference.Contains(':', StringComparison.Ordinal) && reference != root.digest)
                    throw new OciDistributionException("The image manifest does not match its requested digest.");
                using var document = JsonDocument.Parse(root.content);
                RequireManifest(document.RootElement, root.mediaType);
                var pending = new List<(AttestationDescriptor descriptor, string subject)>();
                long remaining = (128 * 1024 * 1024) - root.content.Length;
                if (root.mediaType is OciImageIndexBuilder.MediaType or DockerIndexMediaType)
                {
                    var descriptors = ReadDescriptors(document.RootElement, "manifests");
                    var images = descriptors.Where(item => Annotation(item.Value, "vnd.docker.reference.type") != "attestation-manifest").Select(item => item.Digest).ToHashSet(StringComparer.Ordinal);
                    foreach (var descriptor in descriptors)
                    {
                        if (Annotation(descriptor.Value, "vnd.docker.reference.type") != "attestation-manifest")
                            continue;
                        var subject = Annotation(descriptor.Value, "vnd.docker.reference.digest");
                        if (subject is null || !images.Contains(subject))
                            throw new OciDistributionException("Attestation descriptor does not reference an image in its index.");
                        pending.Add((descriptor, subject));
                    }
                }
                else if (root.mediaType is OciImageIndexBuilder.ImageManifestMediaType or DockerManifestMediaType)
                {
                    var referrers = await this.ReadAttestationReferrersAsync(repository, root.digest, cancellationToken).ConfigureAwait(false);
                    remaining -= referrers.bytes;
                    pending.AddRange(referrers.descriptors.Select(item => (item, root.digest)));
                }
                else
                {
                    throw new OciDistributionException("Attestation inspection requires an image manifest or image index.");
                }

                var result = new List<OciImageAttestation>();
                var seen = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (descriptor, subject) in pending)
                {
                    if (seen.TryGetValue(descriptor.Digest, out var previous))
                    {
                        if (previous != subject)
                            throw new OciDistributionException("An attestation manifest has conflicting image associations.");
                        continue;
                    }

                    seen.Add(descriptor.Digest, subject);
                    var bytes = await ReadAsync(descriptor, manifest: true).ConfigureAwait(false);
                    using var manifest = JsonDocument.Parse(bytes);
                    var value = manifest.RootElement;
                    RequireManifest(value, descriptor.MediaType);
                    if (value.TryGetProperty("artifactType", out var artifact) && artifact.GetString() != AttestationArtifactType)
                        throw new OciDistributionException("Unsupported attestation artifact type.");
                    if (value.TryGetProperty("subject", out var association))
                    {
                        if (association.GetProperty("digest").GetString() != subject)
                            throw new OciDistributionException("Attestation manifest subject does not match its image association.");
                    }
                    else if (root.mediaType is OciImageIndexBuilder.ImageManifestMediaType or DockerManifestMediaType)
                    {
                        throw new OciDistributionException("A referrer attestation manifest must declare its subject.");
                    }

                    foreach (var layer in ReadDescriptors(value, "layers"))
                    {
                        if (layer.MediaType != StatementMediaType)
                            continue;
                        if (result.Count >= 256)
                            throw new OciDistributionException("Attestation inspection exceeds the statement count limit.");
                        var content = await ReadAsync(layer, manifest: false).ConfigureAwait(false);
                        using var statement = JsonDocument.Parse(content);
                        var body = statement.RootElement;
                        var predicate = body.GetProperty("predicateType").GetString();
                        if (body.GetProperty("_type").GetString() is not ("https://in-toto.io/Statement/v0.1" or "https://in-toto.io/Statement/v1")
                            || string.IsNullOrWhiteSpace(predicate)
                            || body.GetProperty("subject").ValueKind != JsonValueKind.Array
                            || body.GetProperty("predicate").ValueKind != JsonValueKind.Object)
                            throw new OciDistributionException("Malformed in-toto statement.");
                        var annotated = Annotation(layer.Value, "in-toto.io/predicate-type");
                        if (annotated is not null && annotated != predicate)
                            throw new OciDistributionException("Statement predicate type does not match its layer annotation.");
                        result.Add(new(subject, descriptor.Digest, layer.Digest, predicate, body.Clone()));
                    }
                }

                return result;

                async Task<byte[]> ReadAsync(AttestationDescriptor descriptor, bool manifest)
                {
                    var limit = Math.Min(remaining, manifest ? ManifestLimit : StatementLimit);
                    if (descriptor.Size > limit)
                        throw new OciDistributionException("Attestation content exceeds the inspection byte limit.");
                    limit = Math.Min(limit, descriptor.Size);
                    byte[] content;
                    if (manifest)
                    {
                        if (descriptor.MediaType is not (OciImageIndexBuilder.ImageManifestMediaType or DockerManifestMediaType))
                            throw new OciDistributionException("Unsupported attestation manifest media type.");
                        var fetched = await this.GetManifestCoreAsync(repository, descriptor.Digest, [descriptor.MediaType], limit, cancellationToken).ConfigureAwait(false);
                        content = fetched.content;
                        if (fetched.digest != descriptor.Digest || fetched.mediaType != descriptor.MediaType)
                            throw new OciDistributionException("Attestation manifest does not match its descriptor.");
                    }
                    else
                    {
                        content = await this.GetBlobCoreAsync(repository, descriptor.Digest, null, limit, cancellationToken).ConfigureAwait(false);
                    }

                    if (content.LongLength != descriptor.Size)
                        throw new OciDistributionException("Attestation content size does not match its descriptor.");
                    remaining -= content.LongLength;
                    return content;
                }
            }
            catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
            {
                throw new OciDistributionException("Malformed OCI attestation metadata.");
            }
        }

        private static void RequireManifest(JsonElement value, string mediaType)
        {
            if (value.GetProperty("schemaVersion").GetInt32() != 2 || (value.TryGetProperty("mediaType", out var declared) && declared.GetString() != mediaType))
                throw new OciDistributionException("Unsupported OCI attestation manifest identity.");
        }

        private static AttestationDescriptor[] ReadDescriptors(JsonElement value, string key)
        {
            var array = value.GetProperty(key);
            if (array.GetArrayLength() > 256)
                throw new OciDistributionException("Attestation inspection exceeds the descriptor count limit.");
            return array.EnumerateArray().Select(item =>
            {
                var mediaType = item.GetProperty("mediaType").GetString()!;
                var digest = item.GetProperty("digest").GetString()!;
                var size = item.GetProperty("size").GetInt64();
                if (digest is null || !Regex.IsMatch(digest, "^sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant) || size < 0 || string.IsNullOrWhiteSpace(mediaType))
                    throw new OciDistributionException("Invalid attestation content descriptor.");
                return new AttestationDescriptor(mediaType, digest, size, item.Clone());
            }).ToArray();
        }

        private static string? Annotation(JsonElement value, string name)
            => value.TryGetProperty("annotations", out var annotations) && annotations.TryGetProperty(name, out var annotation) ? annotation.GetString() : null;

        private async Task<(IReadOnlyList<AttestationDescriptor> descriptors, long bytes)> ReadAttestationReferrersAsync(string repository, string digest, CancellationToken cancellationToken)
        {
            var first = this.Path(repository, $"referrers/{EscapeSegment(digest)}?artifactType={Uri.EscapeDataString(AttestationArtifactType)}");
            Uri? next = first;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var descriptors = new List<AttestationDescriptor>();
            long bytes = 0;
            while (next is not null)
            {
                if (visited.Count >= 32 || !visited.Add(next.AbsoluteUri))
                    throw new OciDistributionException("Attestation referrers pagination exceeds its limit or contains a cycle.");
                using var request = new HttpRequestMessage(HttpMethod.Get, next);
                request.Headers.Accept.ParseAdd(OciImageIndexBuilder.MediaType);
                using var response = await this.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound && visited.Count == 1)
                {
                    var fallback = await this.GetManifestCoreAsync(repository, "sha256-" + digest[7..], [OciImageIndexBuilder.MediaType], ManifestLimit, cancellationToken).ConfigureAwait(false);
                    if (fallback.mediaType != OciImageIndexBuilder.MediaType)
                        throw new OciDistributionException("Unsupported OCI referrers fallback media type.");
                    using var fallbackIndex = JsonDocument.Parse(fallback.content);
                    RequireManifest(fallbackIndex.RootElement, OciImageIndexBuilder.MediaType);
                    return (ReadDescriptors(fallbackIndex.RootElement, "manifests").Where(item => item.Value.TryGetProperty("artifactType", out var artifact) && artifact.GetString() == AttestationArtifactType).ToArray(), fallback.content.LongLength);
                }

                if (response.StatusCode != HttpStatusCode.OK)
                    throw Failure("OCI registry did not return attestation referrers", response);
                if (response.Content.Headers.ContentType?.MediaType != OciImageIndexBuilder.MediaType)
                    throw new OciDistributionException("Unsupported attestation referrers media type.");
                var content = await this.ReadBoundedAsync(response.Content, cancellationToken, ManifestLimit).ConfigureAwait(false);
                bytes += content.LongLength;
                if (bytes > 32 * 1024 * 1024)
                    throw new OciDistributionException("Attestation referrers exceed the pagination byte limit.");
                using var index = JsonDocument.Parse(content);
                RequireManifest(index.RootElement, OciImageIndexBuilder.MediaType);
                descriptors.AddRange(ReadDescriptors(index.RootElement, "manifests").Where(item => item.Value.TryGetProperty("artifactType", out var artifact) && artifact.GetString() == AttestationArtifactType));
                if (descriptors.Count > 256)
                    throw new OciDistributionException("Attestation referrers exceed the descriptor count limit.");
                next = null;
                if (!response.Headers.TryGetValues("Link", out var links))
                    continue;
                foreach (var link in links)
                {
                    var match = Regex.Match(link, "^\\s*<(?<url>[^>]+)>;\\s*rel=\"?next\"?\\s*$", RegexOptions.CultureInvariant);
                    if (!match.Success || next is not null)
                        throw new OciDistributionException("Unsupported attestation referrers pagination link.");
                    next = new Uri(request.RequestUri!, match.Groups["url"].Value);
                    if (next.Scheme != first.Scheme || next.Authority != first.Authority || next.AbsolutePath != first.AbsolutePath || next.UserInfo.Length != 0 || next.Fragment.Length != 0)
                        throw new OciDistributionException("Attestation referrers pagination cannot leave its registry repository.");
                }
            }

            return (descriptors, bytes);
        }

        private sealed record AttestationDescriptor(string MediaType, string Digest, long Size, JsonElement Value);
    }
}
