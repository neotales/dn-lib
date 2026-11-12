using System.Formats.Tar;

namespace Neotales.Docker.Compose.Tests
{

    public sealed class ComposeBuildTests
    {
        [Fact]
        public void Build_request_preserves_secrets_ssh_cache_attestations_and_extra_context()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse("""
                services:
                  app:
                    build:
                      context: .
                      secrets:
                        - source: token
                          target: api_token
                      ssh: [default]
                      cache_to: [type=inline]
                      provenance: mode=max
                      sbom: true
                      additional_contexts: { assets: ./assets }
                secrets:
                  token:
                    environment: BUILD_TEST_TOKEN
                """)]), new ComposeResolveOptions { ValidationMode = ComposeValidationMode.Strict });
            var request = DockerComposeBuilder.CreateRequest(project, "app");
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Severity == ComposeDiagnosticSeverity.Error);
            Assert.Equal("BUILD_TEST_TOKEN", request.BuildSecrets["api_token"].Environment);
            Assert.Equal(string.Empty, request.BuildKitSettings!.Ssh["default"]);
            Assert.Equal("type=inline", Assert.Single(request.BuildKitSettings.CacheTo));
            Assert.Equal("mode=max", request.BuildKitSettings.Provenance);
            Assert.Equal("true", request.BuildKitSettings.Sbom);
            Assert.Equal("./assets", request.BuildKitSettings.AdditionalContexts["assets"]);
            using var engine = new DockerClientBuilder().Build();
            Assert.Null(new DockerComposeBuildKitBuilder(engine).Endpoint);
        }

        [Fact]
        public async Task Default_driver_builds_compose_extra_context_and_inline_cache()
        {
            if (!File.Exists("/var/run/docker.sock"))
            {
                Assert.Skip("The docker driver was not available; DockerDriverTests.Default_driver_build_returns_image_id fails this requirement.");
                return;
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            var root = Path.Combine(Path.GetTempPath(), "compose-driver-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            var tag = "compose-driver-test:" + Guid.NewGuid().ToString("N");
            using var engine = new DockerClientBuilder().WithEndpoint(new Uri("unix:///var/run/docker.sock")).Build();
            try
            {
                await File.WriteAllTextAsync(Path.Combine(root, "Dockerfile"), "FROM scratch\nCOPY --from=assets /data /data\n", timeout.Token);
                await File.WriteAllTextAsync(Path.Combine(root, "assets", "data"), "payload", timeout.Token);
                var request = new ComposeBuildRequest("app", root, Tag: tag)
                {
                    BuildKitSettings = new ComposeBuildSettings(root, null, null, null, null, new Dictionary<string, string>(), new Dictionary<string, string>(), [])
                    {
                        AdditionalContexts = new Dictionary<string, string> { ["assets"] = "./assets" },
                        CacheTo = ["type=inline"],
                        Provenance = "mode=max",
                    },
                };
                var builder = new DockerComposeBuildKitBuilder(engine);
                await foreach (var progress in builder.BuildAsync(request, new ComposeBuildPolicy { ApprovedRoots = [root] }, cancellationToken: timeout.Token))
                    Assert.True(string.IsNullOrEmpty(progress.Response.Error));
                var image = await engine.Images.InspectImageAsync(tag, timeout.Token);
                Assert.StartsWith("sha256:", image.Id);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    await engine.Images.DeleteImageAsync(tag, new ImageDeleteParameters(), cleanup.Token);
                }
                catch (DockerApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                }
            }
        }

        [Fact]
        public void Resolve_preserves_additional_contexts_for_buildkit()
        {
            var project = ComposeProject.Resolve(
                ComposeResolver.Resolve([ComposeDocument.Parse("""
                services:
                  app:
                    build: { context: ., additional_contexts: { base: . } }
                """)]),
                new ComposeResolveOptions { ValidationMode = ComposeValidationMode.Strict });

            Assert.DoesNotContain(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3024"
                    && diagnostic.Severity == ComposeDiagnosticSeverity.Error
                    && diagnostic.Path.EndsWith("additional_contexts", StringComparison.Ordinal));
            Assert.Equal(".", DockerComposeBuilder.CreateRequest(project, "app").BuildKitSettings!.AdditionalContexts["base"]);
        }

        [Fact]
        public void Resolve_maps_supported_long_build_attributes_to_a_build_request()
        {
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse("""
                services:
                  app:
                    image: example/app:test
                    build:
                      context: ./src
                      dockerfile: docker/App.Dockerfile
                      target: runtime
                      platform: linux/amd64
                      pull: true
                      args: { VERSION: "1" }
                      labels: { org.example.component: app }
                      cache_from: [example/cache:latest]
                """)]));
            var request = DockerComposeBuilder.CreateRequest(project, "app");

            Assert.Equal("./src", request.ContextPath);
            Assert.Equal("docker/App.Dockerfile", request.Dockerfile);
            Assert.Equal("runtime", request.Target);
            Assert.Equal("linux/amd64", request.Platform);
            Assert.True(request.Pull);
            Assert.Equal("1", request.Arguments!["VERSION"]);
            Assert.Equal("app", request.Labels!["org.example.component"]);
            Assert.Equal("example/cache:latest", request.CacheFrom!.Single());
            Assert.Equal("example/app:test", request.Tag);
        }

        [Fact]
        public void CreateArchive_is_deterministic_and_confined_to_approved_root()
        {
            var root = AppContext.BaseDirectory;
            var request = new ComposeBuildRequest("app", root, Dockerfile: "Dockerfile", Pull: false, Arguments: new Dictionary<string, string> { ["VERSION"] = "1" }, Labels: new Dictionary<string, string> { ["org.example.test"] = "true" });
            var policy = new ComposeBuildPolicy { ApprovedRoots = [root] };

            using var first = ComposeBuildContext.CreateArchive(request, policy);
            using var second = ComposeBuildContext.CreateArchive(request, policy);

            Assert.Equal(first.ToArray(), second.ToArray());
            Assert.Throws<DockerConfigurationException>(() => ComposeBuildContext.CreateArchive(request with { ContextPath = Path.GetDirectoryName(root)! }, policy));
        }

        [Fact]
        public void CreateArchive_rejects_policy_denied_pulls()
        {
            var root = AppContext.BaseDirectory;
            Assert.Throws<DockerConfigurationException>(() => ComposeBuildContext.CreateArchive(new ComposeBuildRequest("app", root, Pull: true), new ComposeBuildPolicy { ApprovedRoots = [root], AllowPull = false }));
        }

        [Fact]
        public void CreateArchive_applies_dockerignore_patterns_and_directory_semantics()
        {
            string root = Path.Combine(Path.GetTempPath(), $"compose-ignore-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "cache"));
                Directory.CreateDirectory(Path.Combine(root, "src"));
                var dockerignore = """
                    *.log
                    cache/
                    Dockerfile
                    !keep.log
                    """;
                File.WriteAllText(Path.Combine(root, ".dockerignore"), dockerignore);
                File.WriteAllText(Path.Combine(root, "Dockerfile"), "FROM scratch");
                File.WriteAllText(Path.Combine(root, "keep.log"), "keep");
                File.WriteAllText(Path.Combine(root, "debug.log"), "drop");
                File.WriteAllText(Path.Combine(root, "cache", "data.txt"), "drop");
                File.WriteAllText(Path.Combine(root, "src", "app.txt"), "keep");

                using var archive = ComposeBuildContext.CreateArchive(
                    new ComposeBuildRequest("app", root, Dockerfile: "Dockerfile"),
                    new ComposeBuildPolicy { ApprovedRoots = [root] });
                using var reader = new TarReader(archive);
                List<string> names = [];
                TarEntry? entry;
                while ((entry = reader.GetNextEntry()) is not null)
                    names.Add(entry.Name);

                Assert.Contains(".dockerignore", names);
                Assert.Contains("Dockerfile", names);
                Assert.Contains("keep.log", names);
                Assert.Contains("src/app.txt", names);
                Assert.DoesNotContain("debug.log", names);
                Assert.DoesNotContain("cache/data.txt", names);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void CreateArchive_rejects_symlinks_even_when_ignored()
        {
            if (OperatingSystem.IsWindows())
                return;

            string root = Path.Combine(Path.GetTempPath(), $"compose-symlink-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(Path.Combine(root, ".dockerignore"), "ignored");
                Directory.CreateDirectory(Path.Combine(root, "ignored"));
                File.CreateSymbolicLink(
                    Path.Combine(root, "ignored", "link"),
                    "../outside");
                Assert.Throws<DockerConfigurationException>(
                    () => ComposeBuildContext.CreateArchive(
                        new ComposeBuildRequest("app", root),
                        new ComposeBuildPolicy { ApprovedRoots = [root] }));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Build_progress_redacts_supplied_argument_values()
        {
            var progress = DockerComposeBuilder.Redact(new ImageBuildResponse { Stream = "secret-value is visible", Error = "secret-value failed" }, new Dictionary<string, string> { ["TOKEN"] = "secret-value" });

            Assert.DoesNotContain("secret-value", progress.Stream, StringComparison.Ordinal);
            Assert.DoesNotContain("secret-value", progress.Error, StringComparison.Ordinal);
            Assert.Contains("<redacted>", progress.Stream, StringComparison.Ordinal);
        }

        [Fact]
        public void Build_progress_maps_to_the_normalized_service_scoped_contract()
        {
            var update = new ComposeBuildProgress("app", new ImageBuildResponse { Stream = "authorization: Bearer build-token" }) { OperationId = "build-operation" }.ToProgressUpdate();

            Assert.Equal("build-operation", update.OperationId);
            Assert.Equal("app", update.Scope);
            Assert.Equal("build", update.Operation);
            Assert.Equal(DockerProgressState.Running, update.State);
            Assert.DoesNotContain("build-token", update.Detail, StringComparison.Ordinal);
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Integration)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        [Trait(ComposeTestTraits.LongRunning, "true")]
        public async Task Local_daemon_builds_and_tags_the_supported_compose_subset()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_INTEGRATION_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_INTEGRATION_TESTS=1 to run the local Docker Compose build fixture.");
            var root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "build");
            var tag = $"neotales-compose-test:{Guid.NewGuid():N}";
            using var client = new DockerClientBuilder().Build();
            try
            {
                var builder = new DockerComposeBuilder(client);
                var updates = new List<ComposeBuildProgress>();
                await foreach (var update in builder.BuildAsync(new ComposeBuildRequest("app", root, Tag: tag, Labels: new Dictionary<string, string> { ["org.neotales.compose-test"] = "true" }), new ComposeBuildPolicy { ApprovedRoots = [root] }, TestContext.Current.CancellationToken))
                    updates.Add(update);
                var image = await client.Images.InspectImageAsync(tag, TestContext.Current.CancellationToken);
                Assert.NotEmpty(image.Id);
                Assert.All(updates, update => Assert.Equal("app", update.Service));
            }
            finally
            {
                await client.Images.DeleteImageAsync(tag, new ImageDeleteParameters { Force = true }, TestContext.Current.CancellationToken);
            }
        }

        [Fact]
        [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
        [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
        [Trait(ComposeTestTraits.LongRunning, "true")]
        public async Task Rebuild_then_explicit_recreate_replaces_only_the_owned_service()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_COMPOSE_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_COMPOSE_E2E_TESTS=1 to run the Compose rebuild-and-recreate fixture.");

            var root = Path.Combine(Path.GetTempPath(), $"compose-recreate-{Guid.NewGuid():N}");
            var image = $"neotales-compose-recreate:{Guid.NewGuid():N}";
            Directory.CreateDirectory(root);
            var project = ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(
                $$"""
                name: recreatetest{{Guid.NewGuid():N}}
                services:
                  app:
                    image: {{image}}
                """,
                Path.Combine(root, "compose.yaml"))]));
            using var client = new DockerClientBuilder().Build();
            var builder = new DockerComposeBuilder(client);
            var executor = new DockerComposeExecutor(client);
            try
            {
                await File.WriteAllTextAsync(Path.Combine(root, "Dockerfile"), "FROM alpine:3.22\nCMD [\"sh\", \"-c\", \"echo image-one; sleep 30\"]\n", TestContext.Current.CancellationToken);
                await foreach (var _ in builder.BuildAsync(new ComposeBuildRequest("app", root, Tag: image), new ComposeBuildPolicy { ApprovedRoots = [root] }, TestContext.Current.CancellationToken))
                {
                }

                await executor.ApplyAsync(project, new ComposePlanOptions { PullImages = false }, TestContext.Current.CancellationToken);
                var original = Assert.Single(await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken)).Id;

                await File.WriteAllTextAsync(Path.Combine(root, "Dockerfile"), "FROM alpine:3.22\nCMD [\"sh\", \"-c\", \"echo image-two; sleep 30\"]\n", TestContext.Current.CancellationToken);
                await foreach (var _ in builder.BuildAsync(new ComposeBuildRequest("app", root, Tag: image), new ComposeBuildPolicy { ApprovedRoots = [root] }, TestContext.Current.CancellationToken))
                {
                }

                await executor.RecreateAsync(project, new ComposeServiceSelection(["app"]), new ComposePlanOptions { PullImages = false }, TestContext.Current.CancellationToken);

                var replacement = Assert.Single(await executor.PsAsync(project, cancellationToken: TestContext.Current.CancellationToken));
                Assert.NotEqual(original, replacement.Id);
                var logs = new List<string>();
                await foreach (var frame in executor.GetLogsAsync(
                project,
                selection: null,
                parameters: new ContainerLogsParameters { StandardOutput = true, Tail = 10 }, TestContext.Current.CancellationToken))
                    logs.Add(System.Text.Encoding.UTF8.GetString(frame.Frame.Payload.Span));
                Assert.Contains(logs, log => log.Contains("image-two", StringComparison.Ordinal));
            }
            finally
            {
                await executor.DownAsync(project, cancellationToken: TestContext.Current.CancellationToken);
                await client.Images.DeleteImageAsync(image, new ImageDeleteParameters { Force = true }, TestContext.Current.CancellationToken);
                Directory.Delete(root, true);
            }
        }
    }
}
