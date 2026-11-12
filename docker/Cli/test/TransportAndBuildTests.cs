using Neotales.Docker.Cli.Compose;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class TransportAndBuildTests
    {
        [Fact]
        public void Ssh_endpoint_is_rejected_without_starting_an_external_transport()
        {
            var exception = Assert.Throws<DockerConfigurationException>(() => DockerClients.Create("ssh://engine.example", null));
            Assert.Contains("does not start ssh", exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("docker version")]
        [InlineData("docker compose version")]
        [InlineData("ssh engine.example")]
        public void Configured_command_helpers_cannot_launch_external_processes(string expression)
        {
            Assert.Throws<DockerConfigurationException>(() => NdockerComposeConfig.ResolveCommand(expression));
        }

        [Fact]
        public void Configured_url_helper_is_refused_rather_than_launched()
        {
            var directory = Directory.CreateTempSubdirectory("ndocker-no-process-");
            try
            {
                File.WriteAllText(Path.Combine(directory.FullName, "ndocker.json"), "{\"urlCommands\":{\"fixture\":\"ssh\"}}");
                var config = NdockerComposeConfig.Load(directory.FullName);
                Assert.Throws<DockerConfigurationException>(() => config.ResolveUrl("fixture://item"));
                Assert.Equal("https://example.invalid/value", config.ResolveUrl("https://example.invalid/value"));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Fact]
        public void Build_flags_are_bound_to_the_default_driver_library_solve_options()
        {
            var options = CliBuildOptions.Create("app:local", "final", "linux/amd64,linux/arm64", true, true,
                new Dictionary<string, string> { ["VALUE"] = "data" },
                new Dictionary<string, string> { ["purpose"] = "fixture" }, ["app:cache"]);
            Assert.Equal("final", options.FrontendAttributes["target"]);
            Assert.Equal("", options.FrontendAttributes["no-cache"]);
            Assert.Equal("pull", options.FrontendAttributes["image-resolve-mode"]);
            Assert.Equal("data", options.FrontendAttributes["build-arg:VALUE"]);
            Assert.Equal("fixture", options.FrontendAttributes["label:purpose"]);
            Assert.Equal(2, options.Platforms.Count);
            Assert.Equal("moby", Assert.Single(options.ImageExports).Type);
            Assert.Equal("app:local", options.ImageExports[0].Attributes["name"]);
            Assert.Equal("registry", Assert.Single(options.CacheImports).Type);
            Assert.Equal("app:cache", options.CacheImports[0].Attributes["ref"]);
        }

        [Fact]
        public void Build_without_optional_flags_keeps_library_defaults()
        {
            var options = CliBuildOptions.Create(null, null, null, false, false, null, null, null);
            Assert.Empty(options.FrontendAttributes);
            Assert.Empty(options.CacheImports);
            Assert.Empty(options.Platforms);
            Assert.Empty(options.ImageExports);
            Assert.True(options.UseDefaultExporter);
        }
    }
}
