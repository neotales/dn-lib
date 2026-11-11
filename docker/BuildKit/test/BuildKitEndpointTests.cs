namespace Neotales.Docker.BuildKit.Tests
{

    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.Unit)]
    public sealed class BuildKitEndpointTests
    {
        [Fact]
        public void Parse_accepts_an_explicit_tcp_endpoint()
        {
            var endpoint = BuildKitEndpoint.Parse("tcp://127.0.0.1:1234");

            Assert.Equal("tcp://127.0.0.1:1234", endpoint.Address);
            Assert.Null(endpoint.UnixSocketPath);
            Assert.Equal(new Uri("http://127.0.0.1:1234/"), endpoint.HttpTarget);
        }

        [Fact]
        public void Parse_accepts_an_isolated_unix_socket()
        {
            var endpoint = BuildKitEndpoint.Parse("unix:///tmp/neotales-buildkit/daemon.sock");

            Assert.Equal("unix:///tmp/neotales-buildkit/daemon.sock", endpoint.Address);
            Assert.Equal("/tmp/neotales-buildkit/daemon.sock", endpoint.UnixSocketPath);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("buildkitd.sock")]
        [InlineData("docker-container://buildx_buildkit_default")]
        [InlineData("docker://buildx_buildkit_default")]
        [InlineData("kube-pod://buildkit")]
        [InlineData("npipe://./pipe/docker_engine")]
        [InlineData("unix:///var/run/docker.sock")]
        [InlineData("unix:///run/docker.sock")]
        [InlineData("unix:///run/buildkit/buildkitd.sock")]
        [InlineData("unix:///var/run/buildkit/buildkitd.sock")]
        [InlineData("unix:///srv/docker/buildx/current")]
        [InlineData("tcp://127.0.0.1")]
        [InlineData("tcp://user:pass@127.0.0.1:1234")]
        public void Parse_rejects_missing_builders_and_developer_sockets(string address)
        {
            Assert.Throws<BuildKitConfigurationException>(() => BuildKitEndpoint.Parse(address));
        }

        [Fact]
        public void Parse_allows_a_developer_socket_only_when_asked()
        {
            var endpoint = BuildKitEndpoint.Parse(
                "unix:///run/buildkit/buildkitd.sock",
                allowDeveloperBuilder: true);

            Assert.Equal("/run/buildkit/buildkitd.sock", endpoint.UnixSocketPath);
            Assert.Throws<BuildKitConfigurationException>(
                () => BuildKitEndpoint.Parse("docker-container://buildx_buildkit_default", allowDeveloperBuilder: true));
        }
    }
}
