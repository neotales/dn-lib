using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Neotales.Oci.Distribution.Tests
{
    public sealed class OciAttestationTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Registry_index_read_returns_buildkit_provenance_and_sbom(bool artifact)
        {
            using var fixture = Create(artifact);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            var statements = await client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken);
            Assert.Equal(2, statements.Count);
            Assert.Equal("https://slsa.dev/provenance/v0.2", statements[0].PredicateType);
            Assert.Equal("https://spdx.dev/Document", statements[1].PredicateType);
            Assert.All(statements, item => Assert.Equal(fixture.ImageDigest, item.SubjectDigest));
            Assert.All(statements, item => Assert.Equal(fixture.AttestationDigest, item.ManifestDigest));
            Assert.Equal("buildkit", statements[0].Statement.GetProperty("predicate").GetProperty("builder").GetString());
            Assert.Equal("SPDXRef-DOCUMENT", statements[1].Statement.GetProperty("predicate").GetProperty("SPDXID").GetString());
            Assert.Equal(4, fixture.Requests.Count); // index, attestation manifest, two statements; no runnable layers or config.
        }

        [Fact]
        public async Task Direct_image_manifest_reads_oci_referrers_and_returns_the_statement()
        {
            using var fixture = Create(artifact: true, referrers: true);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            var statements = await client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken);
            Assert.Equal(2, statements.Count);
            var query = Uri.UnescapeDataString(fixture.Requests[1].Query);
            Assert.Equal("?artifactType=application/vnd.docker.attestation.manifest.v1+json", query);
            Assert.EndsWith("/referrers/" + fixture.ImageDigest, Uri.UnescapeDataString(fixture.Requests[1].AbsolutePath), StringComparison.Ordinal);
        }

        [Fact]
        public async Task Registry_digest_request_is_verified_without_a_digest_header()
        {
            using var fixture = Create(artifact: true);
            var digest = "sha256:" + new string('a', 64);
            fixture.Responses["/v2/team/app/manifests/" + digest] = fixture.Responses["/v2/team/app/manifests/stable"];
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            await Assert.ThrowsAsync<OciDistributionException>(() => client.GetImageAttestationsAsync("team/app", digest, TestContext.Current.CancellationToken));
            Assert.Single(fixture.Requests);
        }

        [Fact]
        public async Task Referrers_read_follows_same_repository_pagination()
        {
            using var fixture = Create(artifact: true, referrers: true);
            var path = "/v2/team/app/referrers/" + fixture.ImageDigest;
            fixture.Responses[path + "?page=2"] = fixture.Responses[path];
            fixture.Responses[path] = ("{\"schemaVersion\":2,\"mediaType\":\"application/vnd.oci.image.index.v1+json\",\"manifests\":[]}"u8.ToArray(), "application/vnd.oci.image.index.v1+json");
            fixture.ReferrersLink = "<?page=2>; rel=\"next\"";
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            var statements = await client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken);
            Assert.Equal(2, statements.Count);
            Assert.Equal(6, fixture.Requests.Count);
            Assert.Equal("?page=2", fixture.Requests[2].Query);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(8388609)]
        public async Task Attestation_manifest_size_is_checked_against_descriptor_and_limit(long size)
        {
            using var fixture = Create(artifact: true);
            var root = JsonNode.Parse(fixture.Responses["/v2/team/app/manifests/stable"].bytes)!;
            root["manifests"]![1]!["size"] = size;
            fixture.Responses["/v2/team/app/manifests/stable"] = (Bytes(root), "application/vnd.oci.image.index.v1+json");
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            await Assert.ThrowsAsync<OciDistributionException>(() => client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken));
            Assert.Equal(size > 8388608 ? 1 : 2, fixture.Requests.Count);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Registry_rejects_tampered_attestation_manifest_or_statement(bool manifest)
        {
            using var fixture = Create(artifact: true);
            var path = manifest ? "/v2/team/app/manifests/" + fixture.AttestationDigest : "/v2/team/app/blobs/" + fixture.StatementDigest;
            var previous = fixture.Responses[path];
            fixture.Responses[path] = (Encoding.UTF8.GetBytes("{}"), previous.mediaType);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            await Assert.ThrowsAsync<OciDistributionException>(() => client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Registry_rejects_mismatched_predicate_annotation()
        {
            using var fixture = Create(artifact: true, wrongPredicate: true);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            await Assert.ThrowsAsync<OciDistributionException>(() => client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Empty_index_returns_no_attestations_without_fetching_runnable_images()
        {
            using var fixture = Create(artifact: true);
            fixture.Responses["/v2/team/app/manifests/stable"] = ("{\"schemaVersion\":2,\"mediaType\":\"application/vnd.oci.image.index.v1+json\",\"manifests\":[]}"u8.ToArray(), "application/vnd.oci.image.index.v1+json");
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            Assert.Empty(await client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken));
            Assert.Single(fixture.Requests);
        }

        [Fact]
        public async Task Referrers_pagination_cannot_send_credentials_to_another_origin()
        {
            using var fixture = Create(artifact: true, referrers: true);
            fixture.ReferrersLink = "<https://other.example/v2/team/app/referrers/" + fixture.ImageDigest + ">; rel=\"next\"";
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            await Assert.ThrowsAsync<OciDistributionException>(() => client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken));
            Assert.Equal(2, fixture.Requests.Count);
        }

        [Fact]
        public async Task Missing_referrers_support_is_an_error_not_an_empty_list()
        {
            using var fixture = Create(artifact: true, referrers: true);
            fixture.Responses.Remove("/v2/team/app/referrers/" + fixture.ImageDigest);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            await Assert.ThrowsAsync<OciDistributionException>(() => client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Unavailable_referrers_api_reads_the_oci_defined_fallback_tag()
        {
            using var fixture = Create(artifact: true, referrers: true);
            fixture.Responses["/v2/team/app/manifests/sha256-" + fixture.ImageDigest[7..]] = fixture.Responses["/v2/team/app/referrers/" + fixture.ImageDigest];
            fixture.Responses.Remove("/v2/team/app/referrers/" + fixture.ImageDigest);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: fixture);
            var statements = await client.GetImageAttestationsAsync("team/app", "stable", TestContext.Current.CancellationToken);
            Assert.Equal(2, statements.Count);
            Assert.EndsWith("/manifests/sha256-" + fixture.ImageDigest[7..], fixture.Requests[2].AbsolutePath, StringComparison.Ordinal);
        }

        // Independent fixtures follow BuildKit docs/attestations/attestation-storage.md;
        // expected media types and annotations are not taken from the production reader.
        private static RegistryFixture Create(bool artifact, bool referrers = false, bool wrongPredicate = false)
        {
            const string manifestType = "application/vnd.oci.image.manifest.v1+json";
            const string indexType = "application/vnd.oci.image.index.v1+json";
            const string artifactType = "application/vnd.docker.attestation.manifest.v1+json";
            var imageConfig = "{\"architecture\":\"amd64\",\"os\":\"linux\",\"rootfs\":{\"type\":\"layers\",\"diff_ids\":[]}}"u8.ToArray();
            var image = Bytes(new JsonObject { ["schemaVersion"] = 2, ["mediaType"] = manifestType, ["config"] = Descriptor(imageConfig, "application/vnd.oci.image.config.v1+json"), ["layers"] = new JsonArray() });
            var imageDigest = Digest(image);
            var provenance = Bytes(JsonNode.Parse("""
                {"_type":"https://in-toto.io/Statement/v0.1","subject":[],"predicateType":"https://slsa.dev/provenance/v0.2","predicate":{"builder":"buildkit"}}
                """)!);
            var sbom = Bytes(JsonNode.Parse("""
                {"_type":"https://in-toto.io/Statement/v1","subject":[],"predicateType":"https://spdx.dev/Document","predicate":{"SPDXID":"SPDXRef-DOCUMENT"}}
                """)!);
            var layers = new JsonArray();
            foreach (var (body, predicate) in new[] { (provenance, "https://slsa.dev/provenance/v0.2"), (sbom, "https://spdx.dev/Document") })
            {
                var layer = Descriptor(body, "application/vnd.in-toto+json");
                layer["annotations"] = new JsonObject { ["in-toto.io/predicate-type"] = wrongPredicate ? "https://wrong.example/predicate" : predicate };
                layers.Add(layer);
            }

            // An unknown layer type must not be fetched or confused with a statement.
            layers.Add(Descriptor("ignored"u8.ToArray(), "application/vnd.example.unknown"));
            var attestation = new JsonObject
            {
                ["schemaVersion"] = 2,
                ["mediaType"] = manifestType,
                ["config"] = Descriptor("{}"u8.ToArray(), artifact ? "application/vnd.oci.empty.v1+json" : "application/vnd.oci.image.config.v1+json"),
                ["layers"] = layers,
            };
            if (artifact)
            {
                attestation["artifactType"] = artifactType;
                attestation["subject"] = Descriptor(image, manifestType);
            }

            var manifest = Bytes(attestation);
            var attestationDescriptor = Descriptor(manifest, manifestType);
            attestationDescriptor["platform"] = new JsonObject { ["os"] = "unknown", ["architecture"] = "unknown" };
            attestationDescriptor["annotations"] = new JsonObject { ["vnd.docker.reference.type"] = "attestation-manifest", ["vnd.docker.reference.digest"] = imageDigest };
            var descriptors = new JsonArray(Descriptor(image, manifestType), attestationDescriptor.DeepClone());
            var index = Bytes(new JsonObject { ["schemaVersion"] = 2, ["mediaType"] = indexType, ["manifests"] = descriptors });
            attestationDescriptor["artifactType"] = artifactType;
            var referrersIndex = Bytes(new JsonObject { ["schemaVersion"] = 2, ["mediaType"] = indexType, ["manifests"] = new JsonArray(attestationDescriptor) });
            return new RegistryFixture(imageDigest, Digest(manifest), Digest(provenance))
            {
                Responses =
                {
                    ["/v2/team/app/manifests/stable"] = referrers ? (image, manifestType) : (index, indexType),
                    ["/v2/team/app/manifests/" + Digest(manifest)] = (manifest, manifestType),
                    ["/v2/team/app/blobs/" + Digest(provenance)] = (provenance, "application/octet-stream"),
                    ["/v2/team/app/blobs/" + Digest(sbom)] = (sbom, "application/octet-stream"),
                    ["/v2/team/app/referrers/" + imageDigest] = (referrersIndex, indexType),
                },
            };
        }

        private static JsonObject Descriptor(byte[] body, string mediaType)
            => new()
            {
                ["mediaType"] = mediaType,
                ["digest"] = Digest(body),
                ["size"] = body.Length
            };

        private static byte[] Bytes(JsonNode value)
            => Encoding.UTF8.GetBytes(value.ToJsonString());

        private static string Digest(byte[] value)
            => "sha256:" + Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();

        private sealed class RegistryFixture(string imageDigest, string attestationDigest, string statementDigest) : HttpMessageHandler
        {
            internal string ImageDigest { get; } = imageDigest;

            internal string AttestationDigest { get; } = attestationDigest;

            internal string StatementDigest { get; } = statementDigest;

            internal Dictionary<string, (byte[] bytes, string mediaType)> Responses { get; } = new(StringComparer.Ordinal);

            internal List<Uri> Requests { get; } = [];

            internal string? ReferrersLink
            {
                get; set;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Requests.Add(request.RequestUri!);
                Assert.Equal(HttpMethod.Get, request.Method);
                var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
                var secondPage = request.RequestUri.Query.Contains("page=2", StringComparison.Ordinal);
                if (secondPage)
                    path += "?page=2";
                if (!this.Responses.TryGetValue(path, out var response))
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                var message = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(response.bytes) };
                message.Content.Headers.ContentType = new MediaTypeHeaderValue(response.mediaType);
                if (this.ReferrersLink is not null && !secondPage && path.Contains("/referrers/", StringComparison.Ordinal))
                    message.Headers.TryAddWithoutValidation("Link", this.ReferrersLink);
                return Task.FromResult(message);
            }
        }
    }
}
