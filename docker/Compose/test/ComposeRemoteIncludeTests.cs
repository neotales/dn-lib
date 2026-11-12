using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Neotales.Oci.Distribution;

namespace Neotales.Docker.Compose.Tests
{
    public sealed class ComposeRemoteIncludeTests
    {
        // Wire contract: expected types/layout come from docker/compose internal/oci/push.go,
        // not from the writer's own constants or a self-roundtrip.
        [Fact]
        public void Publish_uses_the_compose_project_empty_config_and_raw_yaml_layout()
        {
            var project = Project("""
                name: published
                services:
                  app:
                    image: alpine:3.22
                    tty: true
                    scale: 2
                """);
            var artifact = ComposeOciArtifactBuilder.Create(project);
            Assert.Equal("application/vnd.docker.compose.project", artifact.ArtifactType);
            Assert.Equal("application/vnd.oci.empty.v1+json", artifact.ConfigMediaType);
            Assert.Equal("application/vnd.docker.compose.file+yaml", artifact.LayerMediaType);
            Assert.Equal("{}"u8.ToArray(), artifact.Config);
            using var manifest = JsonDocument.Parse(artifact.Manifest);
            var layer = Assert.Single(manifest.RootElement.GetProperty("layers").EnumerateArray());
            Assert.Equal("compose.yaml", layer.GetProperty("annotations").GetProperty("com.docker.compose.file").GetString());
            Assert.Equal(Digest(artifact.Layer), layer.GetProperty("digest").GetString());
            Assert.Equal(artifact.Layer.Length, layer.GetProperty("size").GetInt64());
            using var source = JsonDocument.Parse(artifact.Layer); // JSON is valid YAML 1.2.
            var service = source.RootElement.GetProperty("services").GetProperty("app");
            Assert.True(service.GetProperty("tty").GetBoolean());
            Assert.Equal(2, service.GetProperty("scale").GetInt32());
            Assert.False(service.TryGetProperty("material_mounts", out _));
            Assert.Empty(ComposeDocument.Parse(Encoding.UTF8.GetString(artifact.Layer)).Diagnostics);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Oci_include_fetches_standard_publish_files_extends_and_env_from_distribution(bool legacy)
        {
            var root = Temporary();
            var fixture = RegistryFixture(legacy);
            var handlers = new List<RegistryHandler>();
            try
            {
                var options = new ComposeResolveOptions
                {
                    RemoteIncludes = new ComposeRemoteIncludeOptions
                    {
                        CacheDirectory = Path.Combine(root, "cache"),
                        OciPolicy = new ComposeOciArtifactPolicy(new HashSet<string>(["registry.example"], StringComparer.Ordinal), RequireDigest: false),
                        RegistryClientFactory = reference =>
                        {
                            var handler = new RegistryHandler(fixture.manifest, fixture.blobs);
                            handlers.Add(handler);
                            return new OciDistributionClient(new Uri("https://" + reference.Registry), handler: handler) { MaxResponseBytes = 16 * 1024 * 1024 };
                        },
                    },
                };
                var document = ComposeDocument.Parse("""
                    name: parent
                    include: [oci://registry.example/team/project:stable]
                    services:
                      local:
                        image: alpine:3.22
                        depends_on: [remote]
                    """, Path.Combine(root, "compose.yaml"));
                var resolved = await ComposeResolver.ResolveAsync([document], options, TestContext.Current.CancellationToken);
                var project = ComposeProject.Resolve(resolved, options);
                Assert.Empty(project.Diagnostics);
                Assert.Equal("parent", project.Name);
                Assert.Equal("alpine:3.22", project.Services["remote"].Image);
                Assert.Equal("inherited", project.Services["remote"].Environment["FROM_BASE"]);
                Assert.Equal("registry", project.Services["remote"].Environment["FROM_ENV"]);
                Assert.Equal("override", project.Services["remote"].Environment["FROM_OVERRIDE"]);
                Assert.Contains("local", project.Services.Keys);
                Assert.Equal(6, Assert.Single(handlers).Requests.Count); // manifest + empty config + four raw files
                Assert.True(handlers[0].Disposed);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Published_source_preserves_literal_interpolation_expressions_for_consumers()
        {
            var project = Project("""
                name: published
                services:
                  app:
                    image: alpine:3.22
                    environment:
                      LITERAL: '$${CONSUMER_VALUE}'
                """);
            var artifact = ComposeOciArtifactBuilder.Create(project);
            var source = ComposeDocument.Parse(Encoding.UTF8.GetString(artifact.Layer));
            var options = new ComposeResolveOptions { Environment = new Dictionary<string, string?> { ["CONSUMER_VALUE"] = "changed" } };
            var consumer = ComposeProject.Resolve(ComposeResolver.Resolve([source], options), options);
            Assert.Equal("${CONSUMER_VALUE}", consumer.Services["app"].Environment["LITERAL"]);
        }

        [Fact]
        public async Task Git_include_uses_the_installed_git_binary_and_merges_a_local_remote_and_nested_include()
        {
            var root = Temporary();
            try
            {
                var repository = Path.Combine(root, "fixture.git");
                Directory.CreateDirectory(Path.Combine(repository, "nested", "parts"));
                await File.WriteAllTextAsync(Path.Combine(repository, "nested", "compose.yaml"), """
                    name: ignored-subproject-name
                    include: [parts/extra.yaml]
                    services:
                      worker:
                        image: alpine:3.22
                    """, TestContext.Current.CancellationToken);
                await File.WriteAllTextAsync(Path.Combine(repository, "nested", "parts", "extra.yaml"), """
                    services:
                      extra:
                        image: alpine:3.22
                        env_file: ./values.env
                    """, TestContext.Current.CancellationToken);
                await File.WriteAllTextAsync(Path.Combine(repository, "nested", "parts", "values.env"), "FROM_GIT=local-fixture\n", TestContext.Current.CancellationToken);
                await GitAsync(root, "init", "--quiet", "--initial-branch=fixture", repository);
                await GitAsync(repository, "add", "--all");
                await GitAsync(repository, "-c", "user.name=ComposeFixture", "-c", "user.email=compose@example.invalid", "commit", "--quiet", "-m", "fixture");
                var remote = new Uri(repository + Path.DirectorySeparatorChar).AbsoluteUri.TrimEnd('/');
                var options = new ComposeResolveOptions
                {
                    RemoteIncludes = new ComposeRemoteIncludeOptions
                    {
                        CacheDirectory = Path.Combine(root, "cache"),
                        AllowedGitRepositories = new HashSet<string>([remote], StringComparer.Ordinal),
                        RegistryClientFactory = _ => throw new InvalidOperationException("A git include must not contact a registry."),
                    },
                };
                var document = ComposeDocument.Parse($$"""
                    name: parent
                    include:
                      - '{{remote}}#fixture:nested'
                    services:
                      local: { image: alpine:3.22 }
                    """, Path.Combine(root, "compose.yaml"));
                var resolved = await ComposeResolver.ResolveAsync([document], options, TestContext.Current.CancellationToken);
                var project = ComposeProject.Resolve(resolved, options);
                Assert.Empty(project.Diagnostics);
                Assert.Equal("parent", project.Name);
                Assert.Contains("worker", project.Services.Keys);
                Assert.Contains("local", project.Services.Keys);
                Assert.Equal("local-fixture", project.Services["extra"].Environment["FROM_GIT"]);
                Assert.StartsWith(Path.Combine(root, "cache"), project.Services["extra"].EnvFiles.Single(), StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Theory]
        [InlineData("../escape.yaml")]
        [InlineData("subdir/file.yaml")]
        [InlineData("..\\escape.yaml")]
        public async Task Oci_source_annotation_cannot_escape_the_cache(string fileName)
        {
            var root = Temporary();
            try
            {
                var fixture = RegistryFixture(false, fileName);
                using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: new RegistryHandler(fixture.manifest, fixture.blobs));
                await Assert.ThrowsAsync<DockerConfigurationException>(() => ComposeOciArtifactRegistry.PullAsync(client, "team/project", "stable", TestContext.Current.CancellationToken, null));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task Digest_reference_is_checked_even_without_a_registry_digest_header()
        {
            var fixture = RegistryFixture(false);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: new RegistryHandler(fixture.manifest, fixture.blobs));
            await Assert.ThrowsAsync<DockerConfigurationException>(() => ComposeOciArtifactRegistry.PullAsync(client, "team/project", "sha256:" + new string('a', 64), TestContext.Current.CancellationToken, null));
        }

        [Theory]
        [InlineData("application/octet-stream", 2)]
        [InlineData("application/vnd.oci.empty.v1+json", -1)]
        [InlineData("application/vnd.oci.empty.v1+json", 16777217)]
        public async Task Invalid_config_descriptors_are_rejected_before_fetching_blobs(string mediaType, long size)
        {
            var fixture = RegistryFixture(false);
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(fixture.manifest)!;
            manifest["config"]!["mediaType"] = mediaType;
            manifest["config"]!["size"] = size;
            using var handler = new RegistryHandler(Encoding.UTF8.GetBytes(manifest.ToJsonString()), fixture.blobs);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: handler);
            await Assert.ThrowsAsync<DockerConfigurationException>(() => ComposeOciArtifactRegistry.PullAsync(client, "team/project", "stable", TestContext.Current.CancellationToken, null));
            Assert.Single(handler.Requests);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task Distribution_limits_manifest_and_blob_responses_with_or_without_content_length(bool blob, bool unknownLength)
        {
            var bytes = "oversized"u8.ToArray();
            using var handler = new BoundedResponseHandler(bytes, unknownLength);
            using var client = new OciDistributionClient(new Uri("https://registry.example"), handler: handler) { MaxResponseBytes = 4 };
            if (blob)
                await Assert.ThrowsAsync<OciDistributionException>(() => client.GetBlobAsync("team/project", Digest(bytes), cancellationToken: TestContext.Current.CancellationToken));
            else
                await Assert.ThrowsAsync<OciDistributionException>(() => client.GetManifestAsync("team/project", "stable", cancellationToken: TestContext.Current.CancellationToken));
        }

        private static ComposeProject Project(string source)
            => ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(source)]));

        private static string Temporary()
        {
            var root = Path.Combine(Path.GetTempPath(), "compose-remote-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static string Digest(byte[] bytes)
            => "sha256:" + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        // Independently authored wire fixture matching docker compose publish, not the library writer.
        private static (byte[] manifest, Dictionary<string, byte[]> blobs) RegistryFixture(bool legacy, string fileName = "compose.yaml")
        {
            var config = "{}"u8.ToArray();
            var files = new[]
            {
                (name: fileName, type: "application/vnd.docker.compose.file+yaml", extends: false, content: "services:\n  remote:\n    extends: { file: base.yaml, service: base }\n    env_file: runtime.env\n"),
                (name: "override.yaml", type: "application/vnd.docker.compose.file+yaml", extends: false, content: "services:\n  remote:\n    environment: { FROM_OVERRIDE: override }\n"),
                (name: "base.yaml", type: "application/vnd.docker.compose.file+yaml", extends: true, content: "services:\n  base:\n    image: alpine:3.22\n    environment: { FROM_BASE: inherited }\n"),
                (name: "runtime.env", type: "application/vnd.docker.compose.envfile", extends: false, content: "FROM_ENV=registry\n"),
            };
            var blobs = new Dictionary<string, byte[]> { [Digest(config)] = config };
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteNumber("schemaVersion", 2);
                writer.WriteString("mediaType", "application/vnd.oci.image.manifest.v1+json");
                if (!legacy)
                    writer.WriteString("artifactType", "application/vnd.docker.compose.project");
                writer.WriteStartObject("config");
                writer.WriteString("mediaType", legacy ? "application/vnd.docker.compose.config.empty.v1+json" : "application/vnd.oci.empty.v1+json");
                writer.WriteString("digest", Digest(config));
                writer.WriteNumber("size", config.Length);
                writer.WriteEndObject();
                writer.WriteStartArray("layers");
                foreach (var file in files)
                {
                    var content = Encoding.UTF8.GetBytes(file.content);
                    var digest = Digest(content);
                    blobs[digest] = content;
                    writer.WriteStartObject();
                    writer.WriteString("mediaType", file.type);
                    writer.WriteString("digest", digest);
                    writer.WriteNumber("size", content.Length);
                    writer.WriteStartObject("annotations");
                    writer.WriteString(file.type.EndsWith("envfile", StringComparison.Ordinal) ? "com.docker.compose.envfile" : "com.docker.compose.file", file.name);
                    if (file.extends)
                        writer.WriteString("com.docker.compose.extends", "true");
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            return (stream.ToArray(), blobs);
        }

        private static async Task GitAsync(string directory, params string[] arguments)
        {
            var start = new ProcessStartInfo("git") { WorkingDirectory = directory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The git binary on PATH is required for this test.");
            var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            await Task.WhenAll(output, error);
            Assert.Equal(0, process.ExitCode);
        }

        private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
                => stream.WriteAsync(bytes).AsTask();

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }

        private sealed class BoundedResponseHandler(byte[] bytes, bool unknownLength) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = unknownLength ? new UnknownLengthContent(bytes) : new ByteArrayContent(bytes) });
        }

        private sealed class RegistryHandler(byte[] manifest, IReadOnlyDictionary<string, byte[]> blobs) : HttpMessageHandler
        {
            public List<Uri> Requests { get; } = [];

            public bool Disposed
            {
                get; private set;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Requests.Add(request.RequestUri!);
                var path = request.RequestUri!.AbsolutePath;
                byte[] content;
                string mediaType;
                if (path.Contains("/manifests/", StringComparison.Ordinal))
                {
                    content = manifest;
                    mediaType = "application/vnd.oci.image.manifest.v1+json";
                }
                else
                {
                    var digest = Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
                    content = blobs[digest];
                    mediaType = "application/octet-stream";
                }

                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
                response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
                return Task.FromResult(response);
            }

            protected override void Dispose(bool disposing)
            {
                this.Disposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
