using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Neotales.Oci.Distribution
{

    /// <summary>
    /// Credential material supplied per OCI Distribution request and never retained by the client.
    /// </summary>
    /// <param name="Scheme">The authentication scheme, for example <c>Bearer</c> or <c>Basic</c>.</param>
    /// <param name="Parameter">The scheme's parameter, which is a token or a base64 encoded pair.</param>
    public sealed record OciRegistryCredential(string Scheme, string Parameter)
    {
        /// <summary>Creates a bearer credential from an issued token.</summary>
        /// <param name="token">The token the registry's token endpoint issued.</param>
        /// <returns>A credential whose scheme is <c>Bearer</c>.</returns>
        public static OciRegistryCredential Bearer(string token)
        {
            return new OciRegistryCredential("Bearer", token);
        }

        /// <summary>Creates a basic credential from a user name and a password.</summary>
        /// <param name="username">The user name presented to the registry or its token endpoint.</param>
        /// <param name="password">The password presented alongside the user name.</param>
        /// <returns>
        /// A credential whose scheme is <c>Basic</c> and whose parameter is the base64
        /// encoding of <c>username:password</c> in UTF-8.
        /// </returns>
        public static OciRegistryCredential Basic(string username, string password)
        {
            var pair = Encoding.UTF8.GetBytes($"{username}:{password}");
            return new OciRegistryCredential("Basic", Convert.ToBase64String(pair));
        }
    }

    /// <summary>
    /// Supplies scoped credentials without requiring a distribution client to persist them.
    /// </summary>
    public interface IOciRegistryCredentialProvider
    {
        /// <summary>Gets the credential to present on one request.</summary>
        /// <param name="requestUri">
        /// The absolute URI about to be sent, so a provider can return a credential scoped
        /// to a host, a repository or a challenge realm rather than a single global secret.
        /// </param>
        /// <param name="cancellationToken">A token that cancels the credential lookup.</param>
        /// <returns>
        /// The credential to present, or <see langword="null"/> to send the request with no
        /// <c>Authorization</c> header and let the registry issue a challenge.
        /// </returns>
        ValueTask<OciRegistryCredential?> GetCredentialAsync(
            Uri requestUri,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Failure returned by an OCI Distribution endpoint, or by the client checking what the
    /// endpoint returned.
    /// </summary>
    public sealed class OciDistributionException : Exception
    {
        /// <summary>Initializes a new instance of the <see cref="OciDistributionException"/> class.</summary>
        /// <param name="message">The failure, naming the operation and what the registry answered.</param>
        /// <param name="statusCode">
        /// The HTTP status the registry returned, when the failure came from a response.
        /// <see langword="null"/> when the client rejected the exchange without a status,
        /// for example a digest that did not match the content.
        /// </param>
        public OciDistributionException(string message, HttpStatusCode? statusCode = null)
            : base(message)
        {
            this.StatusCode = statusCode;
        }

        /// <summary>
        /// Gets the HTTP status the registry returned, or <see langword="null"/> when the
        /// client rejected the exchange before or without reading a status.
        /// </summary>
        public HttpStatusCode? StatusCode
        {
            get;
        }
    }

    /// <summary>A credential-free progress update for a registry blob transfer.</summary>
    /// <param name="Repository">The repository the blob belongs to.</param>
    /// <param name="Digest">The digest of the blob, as <c>sha256:</c> and 64 lowercase hex characters.</param>
    /// <param name="TransferredBytes">How many bytes have been sent or received so far.</param>
    /// <param name="TotalBytes">
    /// The length of the transfer. A registry that does not send a content length reports zero
    /// until the last update, which is also the one that carries <see cref="Completed"/>.
    /// </param>
    /// <param name="Completed">
    /// Whether this is the final update for the transfer, and whether the content has been
    /// verified against <paramref name="Digest"/>.
    /// </param>
    public sealed record OciTransferProgress(
        string Repository,
        string Digest,
        long TransferredBytes,
        long TotalBytes,
        bool Completed);

    /// <summary>
    /// Minimal OCI Distribution v2 blob and manifest transport. It deliberately contains no
    /// Compose or Docker Engine behavior.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The client owns the <see cref="HttpClient"/> it builds and disposes it, unless a
    /// <see cref="HttpMessageHandler"/> was supplied, in which case the handler is owned too.
    /// There is no way to hand the client an <see cref="HttpClient"/> the caller owns, because
    /// disposing an <see cref="HttpClient"/> the caller still holds is a defect in a long lived
    /// process, and the client cannot tell the two cases apart after construction.
    /// </para>
    /// <para>
    /// Every method verifies what the registry returned rather than trusting it: a blob is
    /// hashed before it is handed back, a manifest is checked against
    /// <c>Docker-Content-Digest</c> when the registry sends one, and an upload location is
    /// required to be on the same origin as the registry so a redirect cannot move a blob, or
    /// a credential, somewhere else.
    /// </para>
    /// </remarks>
    public sealed class OciDistributionClient : IDisposable
    {
        private static readonly Regex challengeParameter =
            new("(?:^|,)\\s*([^=]+)=\\\"([^\\\"]*)\\\"", RegexOptions.CultureInvariant);

        private static readonly Regex repositoryName = new(
            "^[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*(?:/[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*)*$",
            RegexOptions.CultureInvariant);

        private readonly IOciRegistryCredentialProvider? credentials;
        private readonly HttpClient http;
        private readonly bool ownsClient;

        /// <summary>Gets the maximum bytes buffered for a manifest or blob response. Defaults to unlimited for compatibility; artifact loaders should set a finite limit.</summary>
        public long MaxResponseBytes { get; init; } = long.MaxValue;

        /// <summary>Initializes a new instance of the <see cref="OciDistributionClient"/> class.</summary>
        /// <param name="registry">
        /// The registry base URI. It must be absolute, use HTTP or HTTPS, and carry no query
        /// and no fragment. A path is allowed and becomes the prefix of every request, which
        /// is how a registry behind a reverse proxy is addressed.
        /// </param>
        /// <param name="credentials">
        /// The credential provider consulted before every request, or <see langword="null"/>
        /// to send unauthenticated requests and answer a bearer challenge from the registry's
        /// own token endpoint.
        /// </param>
        /// <param name="handler">
        /// The message handler to send through, or <see langword="null"/> for the default.
        /// Supplying one is how a caller adds retries, a proxy or a test double; the client
        /// takes ownership of it and disposes it with itself.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="registry"/> is not an absolute HTTP or HTTPS URI, or it carries a
        /// query or a fragment.
        /// </exception>
        public OciDistributionClient(
            Uri registry,
            IOciRegistryCredentialProvider? credentials = null,
            HttpMessageHandler? handler = null)
        {
            ArgumentNullException.ThrowIfNull(registry);

            if (!registry.IsAbsoluteUri
                || (registry.Scheme != Uri.UriSchemeHttp && registry.Scheme != Uri.UriSchemeHttps)
                || !string.IsNullOrEmpty(registry.Query)
                || !string.IsNullOrEmpty(registry.Fragment))
            {
                throw new ArgumentException(
                    "OCI registry URI must be absolute, use HTTP or HTTPS, and carry no query and no fragment.",
                    nameof(registry));
            }

            // The trailing slash is what stops Uri from treating the last path segment of a
            // registry that has a path prefix as a file name and dropping it when a relative
            // request URI is combined with it.
            var path = registry.AbsolutePath.TrimEnd('/') + "/";
            this.Registry = new UriBuilder(
                registry.Scheme,
                registry.Host,
                registry.IsDefaultPort ? -1 : registry.Port,
                path).Uri;

            this.credentials = credentials;
            this.http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: true);
            this.ownsClient = true;
        }

        /// <summary>
        /// Gets the normalised registry base URI every request is built from, with its path
        /// guaranteed to end in a slash.
        /// </summary>
        public Uri Registry
        {
            get;
        }

        /// <summary>Uploads one content-addressed blob, verifying the supplied or computed digest.</summary>
        /// <param name="repository">
        /// The repository name, in the canonical lowercase form the distribution specification
        /// requires. A name with an uppercase segment, a leading or trailing separator, or a
        /// traversal segment is rejected before a request is sent.
        /// </param>
        /// <param name="content">The blob content.</param>
        /// <param name="digest">
        /// The digest the caller expects, or <see langword="null"/> to compute it. When it is
        /// supplied it is checked against the content before anything is sent, so a mismatch
        /// costs no bandwidth.
        /// </param>
        /// <param name="progress">
        /// The sink for transfer updates, or <see langword="null"/> for none. The updates carry
        /// no credential material.
        /// </param>
        /// <param name="cancellationToken">A token that cancels the upload.</param>
        /// <returns>The digest the blob was published under.</returns>
        /// <exception cref="ArgumentException"><paramref name="repository"/> is not canonical.</exception>
        /// <exception cref="OciDistributionException">
        /// The supplied digest does not match the content, the registry answered the upload
        /// session with a status other than <see cref="HttpStatusCode.Accepted"/>, returned no
        /// upload location, returned a location on another origin, or refused to complete the
        /// upload.
        /// </exception>
        public async Task<string> UploadBlobAsync(
            string repository,
            ReadOnlyMemory<byte> content,
            string? digest = null,
            IProgress<OciTransferProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var expected = digest ?? Digest(content.Span);

            if (digest is not null && !string.Equals(digest, Digest(content.Span), StringComparison.Ordinal))
            {
                throw new OciDistributionException("Blob digest does not match the supplied content.");
            }

            var start = await this
                .SendAsync(new HttpRequestMessage(HttpMethod.Post, this.Path(repository, "blobs/uploads/")), cancellationToken)
                .ConfigureAwait(false);

            using (start)
            {
                if (start.StatusCode != HttpStatusCode.Accepted)
                {
                    throw Failure("OCI registry did not accept blob upload", start);
                }

                var location = start.Headers.Location
                    ?? throw new OciDistributionException("OCI registry blob upload response is missing Location.");

                var upload = location.IsAbsoluteUri ? location : new Uri(this.Registry, location);

                // The location decides where the content and the credential go. A registry
                // that answers with another origin has either been misconfigured or is asking
                // the client to send a blob, and its credential, to a host the caller did not name.
                if (!SameOrigin(this.Registry, upload) || !string.IsNullOrEmpty(upload.Fragment))
                {
                    throw new OciDistributionException(
                        "OCI registry blob upload location is outside the configured registry.");
                }

                var builder = new UriBuilder(upload);
                builder.Query = string.IsNullOrEmpty(builder.Query)
                    ? "digest=" + Uri.EscapeDataString(expected)
                    : builder.Query.TrimStart('?') + "&digest=" + Uri.EscapeDataString(expected);
                upload = builder.Uri;

                progress?.Report(new OciTransferProgress(repository, expected, 0, content.Length, false));

                using var request = new HttpRequestMessage(HttpMethod.Put, upload)
                {
                    Content = new OciProgressContent(content, repository, expected, progress),
                };

                using var finish = await this.SendAsync(request, cancellationToken).ConfigureAwait(false);

                if (finish.StatusCode is not HttpStatusCode.Created and not HttpStatusCode.Accepted)
                {
                    throw Failure("OCI registry did not complete blob upload", finish);
                }
            }

            return expected;
        }

        /// <summary>Publishes an already verified manifest under a tag or digest reference.</summary>
        /// <param name="repository">The repository name, in the canonical lowercase form.</param>
        /// <param name="reference">
        /// The tag or digest to publish under. It is escaped as one path segment, so a tag
        /// containing a slash cannot address a different repository.
        /// </param>
        /// <param name="manifest">
        /// The manifest bytes, already verified by the caller. The client publishes them as
        /// given and does not re-serialise them, so the bytes that were verified are the bytes
        /// that are stored.
        /// </param>
        /// <param name="mediaType">The manifest media type to send in the content type header.</param>
        /// <param name="cancellationToken">A token that cancels the publication.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous publication.</returns>
        /// <exception cref="ArgumentException"><paramref name="repository"/> is not canonical.</exception>
        /// <exception cref="OciDistributionException">
        /// The registry answered with a status other than <see cref="HttpStatusCode.Created"/>.
        /// </exception>
        public async Task PutManifestAsync(
            string repository,
            string reference,
            ReadOnlyMemory<byte> manifest,
            string mediaType,
            CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Put,
                this.Path(repository, $"manifests/{EscapeSegment(reference)}"))
            {
                Content = new ByteArrayContent(manifest.ToArray()),
            };

            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);

            using var response = await this.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode != HttpStatusCode.Created)
            {
                throw Failure("OCI registry did not accept manifest", response);
            }
        }

        /// <summary>Fetches manifest bytes and returns the registry-selected media type.</summary>
        /// <param name="repository">The repository name, in the canonical lowercase form.</param>
        /// <param name="reference">The tag or digest to read, escaped as one path segment.</param>
        /// <param name="acceptedMediaTypes">
        /// The media types to advertise in the <c>Accept</c> header, or <see langword="null"/>
        /// to accept whatever the registry chooses. Supplying them lets a registry that holds
        /// both a schema 2 manifest and an OCI manifest answer with the one the caller wants.
        /// </param>
        /// <param name="cancellationToken">A token that cancels the read.</param>
        /// <returns>
        /// The manifest bytes, the media type the registry selected, and the digest computed
        /// from the bytes rather than copied from a header.
        /// </returns>
        /// <exception cref="ArgumentException"><paramref name="repository"/> is not canonical.</exception>
        /// <exception cref="OciDistributionException">
        /// The registry answered with a status other than <see cref="HttpStatusCode.OK"/>, or
        /// the content does not match the <c>Docker-Content-Digest</c> header the registry sent.
        /// </exception>
        public async Task<(byte[] content, string mediaType, string digest)> GetManifestAsync(
            string repository,
            string reference,
            IReadOnlyList<string>? acceptedMediaTypes = null,
            CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                this.Path(repository, $"manifests/{EscapeSegment(reference)}"));

            if (acceptedMediaTypes is not null)
            {
                foreach (var mediaType in acceptedMediaTypes)
                {
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(mediaType));
                }
            }

            using var response = await this.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw Failure("OCI registry did not return manifest", response);
            }

            var content = await this.ReadBoundedAsync(response.Content, cancellationToken).ConfigureAwait(false);
            var computedDigest = Digest(content);

            // The header is a claim by the registry about what it sent. Checking it is what
            // turns a registry that served the wrong bytes for a digest into a failure rather
            // than a manifest that fails to apply somewhere further along.
            var digest = response.Headers.TryGetValues("Docker-Content-Digest", out var values)
                ? values.SingleOrDefault()
                : null;

            if (digest is not null && !string.Equals(digest, computedDigest, StringComparison.Ordinal))
            {
                throw new OciDistributionException(
                    "OCI registry manifest content does not match Docker-Content-Digest.");
            }

            return (content, response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream", computedDigest);
        }

        /// <summary>Fetches a blob and verifies its digest before returning bytes.</summary>
        /// <param name="repository">The repository name, in the canonical lowercase form.</param>
        /// <param name="digest">
        /// The digest to read, as <c>sha256:</c> and 64 lowercase hex characters. It is
        /// escaped as one path segment.
        /// </param>
        /// <param name="progress">The sink for transfer updates, or <see langword="null"/> for none.</param>
        /// <param name="cancellationToken">A token that cancels the read.</param>
        /// <returns>The verified blob bytes.</returns>
        /// <exception cref="ArgumentException"><paramref name="repository"/> is not canonical.</exception>
        /// <exception cref="OciDistributionException">
        /// The registry answered with a status other than <see cref="HttpStatusCode.OK"/>, or
        /// the content it sent does not hash to <paramref name="digest"/>.
        /// </exception>
        public async Task<byte[]> GetBlobAsync(
            string repository,
            string digest,
            IProgress<OciTransferProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            using var response = await this
                .SendAsync(
                    new HttpRequestMessage(HttpMethod.Get, this.Path(repository, $"blobs/{EscapeSegment(digest)}")),
                    cancellationToken)
                .ConfigureAwait(false);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw Failure("OCI registry did not return blob", response);
            }

            var total = response.Content.Headers.ContentLength;
            if (total > this.MaxResponseBytes)
                throw new OciDistributionException("OCI response exceeds the configured byte limit.");
            progress?.Report(new OciTransferProgress(repository, digest, 0, total ?? 0, false));

            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            long transferred = 0;

            while (true)
            {
                var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

                if (read == 0)
                {
                    break;
                }

                if (transferred > this.MaxResponseBytes - read)
                    throw new OciDistributionException("OCI response exceeds the configured byte limit.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                transferred += read;
                progress?.Report(new OciTransferProgress(repository, digest, transferred, total ?? 0, false));
            }

            var content = output.ToArray();

            // A registry that returns bytes for a digest is either corrupt or hostile, and
            // both look the same to a caller that did not check.
            if (!string.Equals(Digest(content), digest, StringComparison.Ordinal))
            {
                throw new OciDistributionException("OCI registry blob content does not match requested digest.");
            }

            progress?.Report(new OciTransferProgress(repository, digest, content.Length, total ?? content.Length, true));
            return content;
        }

        /// <summary>
        /// Disposes the <see cref="HttpClient"/> this client created, and the message handler
        /// it was given.
        /// </summary>
        /// <remarks>
        /// Calling this more than once is safe and does nothing after the first call.
        /// </remarks>
        public void Dispose()
        {
            if (this.ownsClient)
            {
                this.http.Dispose();
            }
        }

        private static bool TryBearerChallenge(
            HttpResponseMessage response,
            out Uri realm,
            out string? service,
            out string? scope)
        {
            realm = null!;
            service = null;
            scope = null;

            var challenge = response.Headers.WwwAuthenticate
                .FirstOrDefault(value => string.Equals(value.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase));

            if (challenge?.Parameter is null)
            {
                return false;
            }

            var values = challengeParameter
                .Matches(challenge.Parameter)
                .ToDictionary(
                    match => match.Groups[1].Value,
                    match => match.Groups[2].Value,
                    StringComparer.OrdinalIgnoreCase);

            if (!values.TryGetValue("realm", out var text)
                || !Uri.TryCreate(text, UriKind.Absolute, out var parsedRealm)
                || (parsedRealm.Scheme != Uri.UriSchemeHttp && parsedRealm.Scheme != Uri.UriSchemeHttps))
            {
                return false;
            }

            realm = parsedRealm;
            values.TryGetValue("service", out service);
            values.TryGetValue("scope", out scope);
            return true;
        }

        private static async Task<HttpRequestMessage> CloneAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var clone = new HttpRequestMessage(request.Method, request.RequestUri);

            foreach (var header in request.Headers)
            {
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            if (request.Content is not null)
            {
                var bytes = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                clone.Content = new ByteArrayContent(bytes);

                foreach (var header in request.Content.Headers)
                {
                    clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            return clone;
        }

        private static bool SameOrigin(Uri left, Uri right)
        {
            return string.Equals(left.Scheme, right.Scheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase)
                && left.Port == right.Port;
        }

        private static string EscapeSegment(string value)
        {
            return Uri.EscapeDataString(value);
        }

        private static string Digest(ReadOnlySpan<byte> value)
        {
            return "sha256:" + Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
        }

        private static OciDistributionException Failure(string action, HttpResponseMessage response)
        {
            return new OciDistributionException(
                $"{action}: {(int)response.StatusCode} ({response.ReasonPhrase}).",
                response.StatusCode);
        }

        private async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await this.ApplyCredentialAsync(request, cancellationToken).ConfigureAwait(false);

            // The retry is built before the first send rather than after the challenge, because
            // a request that carries content has already been consumed by the time the
            // registry answers 401, and a request cannot be sent twice.
            var retry = await CloneAsync(request, cancellationToken).ConfigureAwait(false);
            var response = await this.http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode != HttpStatusCode.Unauthorized
                || !TryBearerChallenge(response, out var realm, out var service, out var scope))
            {
                retry.Dispose();
                return response;
            }

            response.Dispose();

            try
            {
                var token = await this.GetBearerTokenAsync(realm, service, scope, cancellationToken).ConfigureAwait(false);
                retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return await this.http.SendAsync(retry, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                retry.Dispose();
                throw;
            }
        }

        private async Task ApplyCredentialAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var credential = this.credentials is null
                ? null
                : await this.credentials.GetCredentialAsync(request.RequestUri!, cancellationToken).ConfigureAwait(false);

            if (credential is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(credential.Scheme, credential.Parameter);
            }
        }

        private async Task<string> GetBearerTokenAsync(
            Uri realm,
            string? service,
            string? scope,
            CancellationToken cancellationToken)
        {
            var builder = new UriBuilder(realm);
            var query = new List<string>();

            if (!string.IsNullOrEmpty(builder.Query))
            {
                query.Add(builder.Query.TrimStart('?'));
            }

            if (!string.IsNullOrEmpty(service))
            {
                query.Add("service=" + Uri.EscapeDataString(service));
            }

            if (!string.IsNullOrEmpty(scope))
            {
                query.Add("scope=" + Uri.EscapeDataString(scope));
            }

            builder.Query = string.Join("&", query);

            using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
            await this.ApplyCredentialAsync(request, cancellationToken).ConfigureAwait(false);

            using var response = await this.http.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw Failure("OCI registry token endpoint did not return a token", response);
            }

            using var document = JsonDocument
                .Parse(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));

            // The distribution specification names the field `token`; the OAuth 2 shape several
            // registries return instead names it `access_token`. Both are accepted, and nothing
            // else is, so a token endpoint answering with an error document fails here.
            if (!document.RootElement.TryGetProperty("token", out var token)
                && !document.RootElement.TryGetProperty("access_token", out token))
            {
                throw new OciDistributionException("OCI registry token endpoint response has no token.");
            }

            return token.GetString()
                ?? throw new OciDistributionException("OCI registry token endpoint response has an empty token.");
        }

        private Uri Path(string repository, string suffix)
        {
            if (!repositoryName.IsMatch(repository))
            {
                throw new ArgumentException(
                    "OCI repository must use canonical lowercase path segments.",
                    nameof(repository));
            }

            var escapedRepository = string.Join('/', repository.Split('/').Select(Uri.EscapeDataString));
            return new Uri(this.Registry, $"v2/{escapedRepository}/{suffix}");
        }

        private async Task<byte[]> ReadBoundedAsync(HttpContent content, CancellationToken cancellationToken)
        {
            if (content.Headers.ContentLength > this.MaxResponseBytes)
                throw new OciDistributionException("OCI response exceeds the configured byte limit.");
            await using var input = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            while (true)
            {
                var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    return output.ToArray();
                if (output.Length > this.MaxResponseBytes - read)
                    throw new OciDistributionException("OCI response exceeds the configured byte limit.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }

        private sealed class OciProgressContent : HttpContent
        {
            private readonly ReadOnlyMemory<byte> value;
            private readonly string repository;
            private readonly string digest;
            private readonly IProgress<OciTransferProgress>? progress;

            internal OciProgressContent(
                ReadOnlyMemory<byte> value,
                string repository,
                string digest,
                IProgress<OciTransferProgress>? progress)
            {
                this.value = value;
                this.repository = repository;
                this.digest = digest;
                this.progress = progress;
            }

            /// <summary>
            /// Reports the content length up front, so the registry can reject an oversized
            /// blob before reading it rather than after.
            /// </summary>
            /// <param name="length">The content length, which is known.</param>
            /// <returns>Always <see langword="true"/>.</returns>
            protected override bool TryComputeLength(out long length)
            {
                length = this.value.Length;
                return true;
            }

            /// <summary>Writes the content, reporting progress as each block goes out.</summary>
            /// <param name="stream">The stream to write to.</param>
            /// <param name="context">
            /// The transport context, which is unused. Blob content is not compressed on the
            /// way to a registry, so there is nothing to negotiate.
            /// </param>
            /// <param name="cancellationToken">A token that cancels the write.</param>
            /// <returns>A <see cref="Task"/> representing the asynchronous write.</returns>
            protected override async Task SerializeToStreamAsync(
                Stream stream,
                TransportContext? context,
                CancellationToken cancellationToken)
            {
                const int blockSize = 81920;
                var transferred = 0;

                while (transferred < this.value.Length)
                {
                    var count = Math.Min(blockSize, this.value.Length - transferred);
                    await stream
                        .WriteAsync(this.value.Slice(transferred, count), cancellationToken)
                        .ConfigureAwait(false);
                    transferred += count;
                    this.progress?.Report(new OciTransferProgress(
                        this.repository,
                        this.digest,
                        transferred,
                        this.value.Length,
                        transferred == this.value.Length));
                }
            }

            /// <summary>Writes the content, reporting progress as each block goes out.</summary>
            /// <param name="stream">The stream to write to.</param>
            /// <param name="context">The transport context, which is unused.</param>
            /// <returns>A <see cref="Task"/> representing the asynchronous write.</returns>
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            {
                return this.SerializeToStreamAsync(stream, context, CancellationToken.None);
            }
        }
    }
}
