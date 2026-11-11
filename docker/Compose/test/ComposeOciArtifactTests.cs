using System.Net;
using System.Net.Http.Headers;
using System.Text;

using Neotales.Oci.Distribution;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeOciArtifactTests
    {
        [Fact]
        public void Create_is_deterministic_and_has_verifiable_digests()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine:3.22
                    environment: [LOG_LEVEL=info]
                """);

            var first = ComposeOciArtifactBuilder.Create(project);
            var second = ComposeOciArtifactBuilder.Create(project);

            Assert.Equal(ComposeOciArtifactBuilder.ArtifactMediaType, first.ArtifactType);
            Assert.Contains(
                ComposeOciArtifactBuilder.ManifestMediaType,
                Encoding.UTF8.GetString(first.Manifest),
                StringComparison.Ordinal);
            Assert.Contains("\"layers\":", Encoding.UTF8.GetString(first.Manifest), StringComparison.Ordinal);
            Assert.DoesNotContain("\"blobs\":", Encoding.UTF8.GetString(first.Manifest), StringComparison.Ordinal);
            Assert.Equal(first.Config, second.Config);
            Assert.Equal(first.Layer, second.Layer);
            Assert.Equal(first.Manifest, second.Manifest);
            Assert.Equal(first.ConfigDigest, "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(first.Config)).ToLowerInvariant());
            Assert.Equal(first.LayerDigest, "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(first.Layer)).ToLowerInvariant());
            Assert.Equal(first.ManifestDigest, "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(first.Manifest)).ToLowerInvariant());
            Assert.Equal(first.Config, ComposeOciArtifactVerifier.Verify(first));
        }

        [Fact]
        public void Verify_rejects_tampered_payload_and_unknown_media_type()
        {
            var artifact = ComposeOciArtifactBuilder.Create(Project("""
                services: { app: { image: alpine } }
                """));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactVerifier.Verify(artifact with { Config = [1, 2, 3] }));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactVerifier.Verify(artifact with { ArtifactType = "application/example" }));
            var malformed = "{\"config\":[]}"u8.ToArray();
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactVerifier.Verify(artifact with
            {
                Manifest = malformed,
                ManifestDigest = "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(malformed)).ToLowerInvariant(),
            }));
            var withdrawn = Encoding.UTF8.GetBytes(
                Encoding.UTF8.GetString(artifact.Manifest).Replace(
                    ComposeOciArtifactBuilder.ManifestMediaType,
                    "application/vnd.oci.artifact.manifest.v1+json",
                    StringComparison.Ordinal));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactVerifier.Verify(artifact with
            {
                Manifest = withdrawn,
                ManifestDigest = "sha256:" + Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(withdrawn)).ToLowerInvariant(),
            }));
        }

        [Fact]
        public void Resolve_uses_verified_config_then_explicit_local_override()
        {
            var artifact = ComposeOciArtifactBuilder.Create(Project("""
                name: demo
                services: { app: { image: alpine:3.22 } }
                """));

            var resolved = ComposeOciArtifactVerifier.Resolve(artifact, [ComposeDocument.Parse("services: { app: { image: alpine:3.23 } }")]);

            Assert.Equal("artifact", resolved.Name);
            Assert.Equal("alpine:3.23", resolved.Services["app"].Image);
        }

        [Fact]
        public async Task Registry_round_trip_uploads_then_pulls_and_verifies_artifact()
        {
            var artifact = ComposeOciArtifactBuilder.Create(Project("""
                services: { app: { image: alpine } }
                """));
            var uploadHandler = new RecordingHandler(
                UploadAccepted(),
                new(HttpStatusCode.Created),
                UploadAccepted(),
                new(HttpStatusCode.Created),
                new(HttpStatusCode.Created));
            using (var upload = new OciDistributionClient(new Uri("https://registry.example"), handler: uploadHandler))
            {
                await ComposeOciArtifactRegistry.PublishAsync(upload, "team/app", "stable", artifact, TestContext.Current.CancellationToken);
            }

            Assert.Equal(5, uploadHandler.Requests.Count);
            Assert.Equal("/v2/team/app/manifests/stable", uploadHandler.Requests[^1].AbsolutePath);

            var manifestResponse = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(artifact.Manifest) };
            manifestResponse.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(
                ComposeOciArtifactBuilder.ManifestMediaType);
            var pullHandler = new RecordingHandler(
                manifestResponse,
                new(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(artifact.Config),
                },
                new(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(artifact.Layer),
                });
            using var pull = new OciDistributionClient(new Uri("https://registry.example"), handler: pullHandler);
            var fetched = await ComposeOciArtifactRegistry.PullAsync(pull, "team/app", "stable", TestContext.Current.CancellationToken, progress: null);

            Assert.Equal(artifact.ManifestDigest, fetched.ManifestDigest);
            Assert.Equal(artifact.Config, fetched.Config);
            Assert.Equal(artifact.Layer, fetched.Layer);
        }

        [Fact]
        public void Oci_reference_requires_explicit_policy_approval()
        {
            var tag = ComposeOciArtifactReference.Parse("oci://registry.example/team/app:stable");
            var digest = ComposeOciArtifactReference.Parse("oci://registry.example/team/app@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");

            Assert.Equal("team/app", tag.Repository);
            Assert.Equal("stable", tag.Reference);
            Assert.Throws<DockerConfigurationException>(() => new ComposeOciArtifactPolicy(RequireDigest: true).Validate(tag));
            new ComposeOciArtifactPolicy(new HashSet<string>(StringComparer.Ordinal) { "registry.example" }, new HashSet<string>(StringComparer.Ordinal) { "team/app" }).Validate(digest);
            Assert.Throws<DockerConfigurationException>(() => new ComposeOciArtifactPolicy(new HashSet<string>(StringComparer.Ordinal) { "other.example" }, RequireDigest: false).Validate(tag));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactReference.Parse("oci://registry.example/team/app@sha256:abc123"));
        }

        [Fact]
        public void Create_rejects_secret_material_sensitive_values_and_host_binds()
        {
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactBuilder.Create(Project("""
                secrets: { token: { external: true } }
                services: { app: { image: alpine, secrets: [token] } }
                """)));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactBuilder.Create(Project("""
                services: { app: { image: alpine, environment: [API_TOKEN=value] } }
                """)));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactBuilder.Create(Project("""
                services: { app: { image: alpine, volumes: ['./host:/data'] } }
                """)));
            Assert.Throws<DockerConfigurationException>(() => ComposeOciArtifactBuilder.Create(Project("""
                services: { app: { image: alpine, build: . } }
                """)));
        }

        private static ComposeProject Project(string yaml)
        {
            var options = new ComposeResolveOptions { ProjectName = "artifact" };
            return ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(yaml)], options), options);
        }

        private static HttpResponseMessage UploadAccepted()
        {
            var response = new HttpResponseMessage(HttpStatusCode.Accepted);
            response.Headers.Location = new Uri("/upload/session", UriKind.Relative);
            return response;
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            internal RecordingHandler(params HttpResponseMessage[] responses)
            {
                this.responses = new(responses);
            }

            private readonly Queue<HttpResponseMessage> responses;

            public List<Uri> Requests { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Requests.Add(request.RequestUri!);
                return Task.FromResult(this.responses.Dequeue());
            }
        }
    }
}
