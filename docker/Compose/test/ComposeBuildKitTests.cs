using Neotales.Docker;
using Neotales.Docker.BuildKit;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeBuildKitTests
    {
        [Fact]
        public void Capture_serves_a_nested_context_and_skips_ignored_files()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "neotales-compose-context-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "src"));
            try
            {
                File.WriteAllText(Path.Combine(root, "Dockerfile"), "FROM scratch\n");
                File.WriteAllText(Path.Combine(root, "src", "App.txt"), "keep");
                File.WriteAllText(Path.Combine(root, "skip.tmp"), "secret");
                File.WriteAllText(Path.Combine(root, ".dockerignore"), "*.tmp\n");

                var files = ComposeBuildKitContext.Capture(root);

                Assert.True(files.TryRead("context", "src/App.txt", out var app));
                Assert.Equal("keep"u8.ToArray(), app.ToArray());
                Assert.True(files.TryRead("context", "Dockerfile", out _));
                Assert.False(files.TryRead("context", "skip.tmp", out _));
                Assert.True(files.TryRead("dockerfile", "Dockerfile", out var dockerfile));
                Assert.Equal("FROM scratch\n", System.Text.Encoding.UTF8.GetString(dockerfile.Span));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Capture_accepts_a_prefixed_dockerfile_path()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "neotales-compose-context-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(Path.Combine(root, "Dockerfile"), "FROM scratch\n");

                var files = ComposeBuildKitContext.Capture(root, "./Dockerfile");

                Assert.True(files.TryRead("dockerfile", "Dockerfile", out var dockerfile));
                Assert.Equal("FROM scratch\n", System.Text.Encoding.UTF8.GetString(dockerfile.Span));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Capture_rejects_a_missing_dockerfile()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "neotales-compose-context-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var exception = Assert.Throws<DockerConfigurationException>(
                    () => ComposeBuildKitContext.Capture(root));

                Assert.Contains(
                    "not inside the build context",
                    exception.Message,
                    StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Capture_rejects_a_dockerfile_outside_the_context()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "neotales-compose-context-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Assert.Throws<DockerConfigurationException>(
                    () => ComposeBuildKitContext.Capture(root, "../Dockerfile"));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Theory]
        [InlineData("sub\\Dockerfile")]
        [InlineData("/etc/Dockerfile")]
        [InlineData("C:\\Dockerfile")]
        public void Capture_rejects_non_relative_dockerfile_paths(string dockerfile)
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "neotales-compose-context-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Assert.Throws<DockerConfigurationException>(
                    () => ComposeBuildKitContext.Capture(root, dockerfile));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Frontend_attributes_carry_compose_build_options()
        {
            var request = new ComposeBuildRequest(
                "app",
                "/tmp/context",
                Target: "runtime",
                Platform: "linux/arm64",
                Arguments: new Dictionary<string, string> { ["VERSION"] = "1.2.3" },
                Labels: new Dictionary<string, string> { ["org.example"] = "value" });

            var attributes = DockerComposeBuildKitBuilder.FrontendAttributes(request);

            Assert.Equal("Dockerfile", attributes["filename"]);
            Assert.Equal("runtime", attributes["target"]);
            Assert.Equal("linux/arm64", attributes["platform"]);
            Assert.Equal("1.2.3", attributes["build-arg:VERSION"]);
            Assert.Equal("value", attributes["label:org.example"]);
            Assert.False(attributes.ContainsKey("image-resolve-mode"));
            Assert.False(attributes.ContainsKey("cache-from"));
        }

        [Fact]
        public void Frontend_attributes_carry_pull_and_cache_from()
        {
            var request = new ComposeBuildRequest(
                "app",
                "/tmp/context",
                Pull: true,
                CacheFrom: ["example/cache:latest", "type=local,src=/tmp/cache"]);

            var attributes = DockerComposeBuildKitBuilder.FrontendAttributes(request);

            Assert.Equal("pull", attributes["image-resolve-mode"]);
            Assert.Equal(
                "example/cache:latest\ntype=local,src=/tmp/cache",
                attributes["cache-from"]);
        }

        [Fact]
        public void Frontend_attributes_skip_empty_cache_entries()
        {
            var request = new ComposeBuildRequest(
                "app",
                "/tmp/context",
                Pull: false,
                CacheFrom: [" ", string.Empty]);

            var attributes = DockerComposeBuildKitBuilder.FrontendAttributes(request);

            Assert.False(attributes.ContainsKey("image-resolve-mode"));
            Assert.False(attributes.ContainsKey("cache-from"));
        }

        [Fact]
        public void A_comma_separated_platform_is_a_multi_platform_build()
        {
            var request = new ComposeBuildRequest(
                "app",
                "/tmp/context",
                Platform: "linux/amd64,linux/arm64");

            var platforms = DockerComposeBuildKitBuilder.ParsePlatforms(request.Platform);

            Assert.Equal(
                ["linux/amd64", "linux/arm64"],
                platforms.Select(platform => platform.ToString()));
            Assert.Equal("linux/amd64,linux/arm64", string.Join(',', platforms));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void A_build_without_a_platform_parses_to_none(string? platform)
        {
            Assert.Empty(DockerComposeBuildKitBuilder.ParsePlatforms(platform));
        }

        [Fact]
        public void A_platform_the_daemon_cannot_be_asked_for_is_refused()
        {
            var request = new ComposeBuildRequest("app", "/tmp/context", Platform: "linux/amd64,notaplatform");

            Assert.Throws<BuildKitConfigurationException>(
                () => DockerComposeBuildKitBuilder.ParsePlatforms(request.Platform));
        }

        [Fact]
        public async Task Handoff_loads_the_docker_export_through_the_engine()
        {
            var images = new RecordingImages();
            var archive = new MemoryStream("tar"u8.ToArray());

            var updates = new List<ImageLoadResponse>();
            await foreach (var update in ComposeBuildKitHandoff.LoadDockerExportAsync(
                images,
                archive,
                TestContext.Current.CancellationToken))
            {
                updates.Add(update);
            }

            Assert.Same(archive, images.Archive);
            Assert.NotNull(images.Parameters);
            Assert.Equal("Loaded image: app:test", Assert.Single(updates).Stream);
        }

        private sealed class RecordingImages : IImageOperations
        {
            public Stream? Archive
            {
                get;
                private set;
            }

            public ImageLoadParameters? Parameters
            {
                get;
                private set;
            }

            public Task<IList<ImageAttestationStatement>> GetImageAttestationsAsync(string name, ImageAttestationParameters? parameters = null, CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public IAsyncEnumerable<ImageLoadResponse> LoadImageAsync(
                Stream archive,
                ImageLoadParameters parameters,
                CancellationToken cancellationToken = default)
            {
                this.Archive = archive;
                this.Parameters = parameters;
                return One();

                static async IAsyncEnumerable<ImageLoadResponse> One()
                {
                    yield return new ImageLoadResponse { Stream = "Loaded image: app:test" };
                    await Task.CompletedTask;
                }
            }

            public Task<IList<ImageSearchResponse>> SearchImagesAsync(
                ImagesSearchParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<IList<ImageDeleteResponse>> DeleteImageAsync(
                string name,
                ImageDeleteParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<IList<ImagesListResponse>> ListImagesAsync(
                ImagesListParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public IAsyncEnumerable<ImagePullResponse> PullImageAsync(
                ImagePullParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public IAsyncEnumerable<ImageBuildResponse> BuildImageAsync(
                Stream context,
                ImageBuildParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task SaveImagesAsync(
                ImageSaveParameters parameters,
                Stream destination,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<ImageInspectResponse> InspectImageAsync(
                string name,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<IList<ImageHistoryResponse>> GetImageHistoryAsync(
                string name,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task TagImageAsync(
                string name,
                ImageTagParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<ImagePruneResponse> PruneImagesAsync(
                ImagePruneParameters? parameters = null,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public IAsyncEnumerable<ImagePullResponse> PushImageAsync(
                string name,
                ImagePushParameters? parameters = null,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public Task<ImageCommitResponse> CommitContainerChangesAsync(
                ImageCommitParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();

            public IAsyncEnumerable<ImagePullResponse> ImportImageAsync(
                ImageImportParameters parameters,
                CancellationToken cancellationToken = default)
                => throw new NotSupportedException();
        }
    }
}
