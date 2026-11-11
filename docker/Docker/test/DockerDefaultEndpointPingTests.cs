using System.Net.Sockets;

namespace Neotales.Docker.Tests
{

    [Trait(DockerTestTraits.Kind, DockerTestTraits.Integration)]
    [Trait(DockerTestTraits.Requirement, DockerTestTraits.DockerDaemon)]
    public sealed class DockerDefaultEndpointPingTests
    {
        [Fact]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.Windows)]
        public async Task Resolved_windows_named_pipe_pings_when_a_daemon_is_present()
        {
            Assert.SkipUnless(OperatingSystem.IsWindows(), "Named-pipe default ping is a Windows contract.");
            await PingResolvedDefaultAsync();
        }

        [Fact]
        [Trait(DockerTestTraits.Platform, DockerTestTraits.MacOS)]
        public async Task Resolved_unix_desktop_socket_pings_when_a_daemon_is_present()
        {
            Assert.SkipUnless(OperatingSystem.IsMacOS(), "Docker Desktop unix default ping is a macOS contract.");
            await PingResolvedDefaultAsync();
        }

        private static async Task PingResolvedDefaultAsync()
        {
            if (!string.Equals(
                Environment.GetEnvironmentVariable("DOCKER_DEFAULT_ENDPOINT_PING"),
                "1",
                StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set DOCKER_DEFAULT_ENDPOINT_PING=1 to ping the resolved default endpoint.");
            }

            var resolved = DockerContextResolver.Resolve();
            Assert.False(
                resolved.Endpoint.AbsoluteUri.Contains("dockerDesktopLinuxEngine", StringComparison.OrdinalIgnoreCase));
            using var client = new DockerClientBuilder().Build();
            try
            {
                await client.System.PingAsync(TestContext.Current.CancellationToken);
            }
            catch (Exception exception) when (exception is
                HttpRequestException or
                IOException or
                SocketException or
                DockerApiException or
                DockerConfigurationException)
            {
                Assert.Skip(
                    "No Docker daemon on the resolved default endpoint.");
            }
        }
    }
}
