using System.Diagnostics;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Xunit;

namespace Neotales.Docker.Cli.E2E
{
    [Trait("Kind", "E2E")]
    [Trait("LongRunning", "true")]
    [Trait("Requirement", "DockerDaemon")]
    public sealed class ResourceCliE2ETests
    {
        [Fact]
        public async Task Network_volume_and_system_commands_run_against_one_dind_daemon()
        {
            RequireOptIn();

            await using var fixture = await SwarmDockerFixture.StartAsync(
                TestContext.Current.CancellationToken);
            string suffix = Guid.NewGuid().ToString("N");
            string networkName = $"ndocker-net-{suffix}";
            string volumeName = $"ndocker-volume-{suffix}";
            bool networkCreated = false;
            bool volumeCreated = false;
            bool networkRemoved = false;
            bool volumeRemoved = false;
            try
            {
                ProcessResult createNetwork = await RunAsync(
                    [
                        "network",
                        "--host",
                        fixture.Host,
                        "create",
                        networkName,
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(createNetwork);
                networkCreated = true;

                ProcessResult listNetworks = await RunAsync(
                    [
                        "network",
                        "--host",
                        fixture.Host,
                        "ls",
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(listNetworks);
                Assert.Contains(
                    networkName,
                    listNetworks.StandardOutput,
                    StringComparison.Ordinal);

                ProcessResult inspectNetwork = await RunAsync(
                    [
                        "network",
                        "--host",
                        fixture.Host,
                        "inspect",
                        networkName,
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(inspectNetwork);
                Assert.Contains(
                    networkName,
                    inspectNetwork.StandardOutput,
                    StringComparison.Ordinal);

                ProcessResult createVolume = await RunAsync(
                    [
                        "volume",
                        "--host",
                        fixture.Host,
                        "create",
                        volumeName,
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(createVolume);
                volumeCreated = true;

                ProcessResult listVolumes = await RunAsync(
                    [
                        "volume",
                        "--host",
                        fixture.Host,
                        "ls",
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(listVolumes);
                Assert.Contains(
                    volumeName,
                    listVolumes.StandardOutput,
                    StringComparison.Ordinal);

                ProcessResult inspectVolume = await RunAsync(
                    [
                        "volume",
                        "--host",
                        fixture.Host,
                        "inspect",
                        volumeName,
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(inspectVolume);
                Assert.Contains(
                    volumeName,
                    inspectVolume.StandardOutput,
                    StringComparison.Ordinal);

                ProcessResult diskUsage = await RunAsync(
                    [
                        "system",
                        "--host",
                        fixture.Host,
                        "df",
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(diskUsage);
                Assert.Contains(
                    "TYPE",
                    diskUsage.StandardOutput,
                    StringComparison.Ordinal);
                Assert.Contains(
                    "Local Volumes",
                    diskUsage.StandardOutput,
                    StringComparison.Ordinal);

                ProcessResult removeNetwork = await RunAsync(
                    [
                        "network",
                        "--host",
                        fixture.Host,
                        "rm",
                        networkName,
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(removeNetwork);
                networkRemoved = true;

                ProcessResult removeVolume = await RunAsync(
                    [
                        "volume",
                        "--host",
                        fixture.Host,
                        "rm",
                        volumeName,
                    ],
                    TestContext.Current.CancellationToken);
                AssertSucceeded(removeVolume);
                volumeRemoved = true;
            }
            finally
            {
                try
                {
                    if (networkCreated && !networkRemoved)
                    {
                        ProcessResult cleanup = await RunAsync(
                            [
                                "network",
                                "--host",
                                fixture.Host,
                                "rm",
                                networkName,
                            ],
                            CancellationToken.None);
                        AssertSucceeded(cleanup);
                    }
                }
                finally
                {
                    if (volumeCreated && !volumeRemoved)
                    {
                        ProcessResult cleanup = await RunAsync(
                            [
                                "volume",
                                "--host",
                                fixture.Host,
                                "rm",
                                volumeName,
                            ],
                            CancellationToken.None);
                        AssertSucceeded(cleanup);
                    }
                }
            }
        }

        [Fact]
        public async Task Context_ls_and_show_resolve_locally_without_dind()
        {
            // Deliberately not behind RequireOptIn, unlike every other test in this
            // project. This one reads the local context store and never opens a
            // client, which is what its name says, and the context commands are the
            // only part of this tool that works on a machine with no daemon at all.
            // Gated, it was the one end to end assertion that could have run on a
            // hosted windows or macos runner and never did; ungated, it is the
            // assertion that the ndocker apphost launches and that its output is
            // parseable, which is the thing a packaging mistake breaks.
            //
            // The six tests that do need a daemon stay behind the opt-in, and what
            // happens when the variable is not set is a recorded skip that names it.
            // See item 3 of .agents/findings-docker-cli.md for why no generated lane
            // sets it yet.
            ProcessResult list = await RunAsync(
                ["context", "ls"],
                TestContext.Current.CancellationToken);
            AssertSucceeded(list);
            Assert.Contains("NAME", list.StandardOutput, StringComparison.Ordinal);
            Assert.Contains("ENDPOINT", list.StandardOutput, StringComparison.Ordinal);

            ProcessResult show = await RunAsync(
                ["context", "show"],
                TestContext.Current.CancellationToken);
            AssertSucceeded(show);
            Assert.False(string.IsNullOrWhiteSpace(show.StandardOutput));
        }

        private static void RequireOptIn()
        {
            if (!string.Equals(
                Environment.GetEnvironmentVariable("NDOCKER_CLI_E2E_TESTS"),
                "1",
                StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set NDOCKER_CLI_E2E_TESTS=1 to run the ndocker E2E tests.");
            }
        }

        private static async Task<ProcessResult> RunAsync(
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken)
        {
            string executable = Path.Combine(
                AppContext.BaseDirectory,
                OperatingSystem.IsWindows() ? "ndocker.exe" : "ndocker");
            ProcessStartInfo startInfo = new()
            {
                FileName = executable,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start ndocker.");

            Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(
                cancellationToken);
            Task<string> standardError = process.StandardError.ReadToEndAsync(
                cancellationToken);
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
                throw;
            }

            return new(
                process.ExitCode,
                await standardOutput.ConfigureAwait(false),
                await standardError.ConfigureAwait(false));
        }

        private static void AssertSucceeded(ProcessResult result)
        {
            string message =
                $"ndocker exited with {result.ExitCode}."
                    + $"{Environment.NewLine}{result.StandardOutput}"
                    + $"{Environment.NewLine}{result.StandardError}";

            Assert.True(
                result.ExitCode == 0,
                message);
        }

        private sealed record ProcessResult(
            int ExitCode,
            string StandardOutput,
            string StandardError);

        private sealed class SwarmDockerFixture : IAsyncDisposable
        {
            private readonly IContainer container;
            private readonly string host;

            public SwarmDockerFixture(IContainer container, string host)
            {
                this.container = container;
                this.host = host;
            }

            public string Host
                => this.host;

            public static async Task<SwarmDockerFixture> StartAsync(
                CancellationToken cancellationToken)
            {
                IContainer container = new ContainerBuilder("docker:29-dind")
                    .WithPrivileged(true)
                    .WithEntrypoint("dockerd")
                    .WithCommand("--host=tcp://0.0.0.0:2375", "--tls=false")
                    .WithPortBinding(2375, true)
                    .Build();
                try
                {
                    await container.StartAsync(cancellationToken).ConfigureAwait(false);
                    int port = container.GetMappedPublicPort(2375);
                    string host = $"tcp://127.0.0.1:{port}";
                    await WaitForApiAsync(port, cancellationToken)
                        .ConfigureAwait(false);
                    return new(container, host);
                }
                catch
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }

            public async ValueTask DisposeAsync()
            {
                await this.container.DisposeAsync().ConfigureAwait(false);
            }

            private static async Task WaitForApiAsync(
                int port,
                CancellationToken cancellationToken)
            {
                using HttpClient client = new();
                client.Timeout = TimeSpan.FromSeconds(2);
                string url = $"http://127.0.0.1:{port}/_ping";
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    try
                    {
                        string body = await client
                            .GetStringAsync(url, cancellationToken)
                            .ConfigureAwait(false);
                        if (string.Equals(body, "OK", StringComparison.Ordinal))
                            return;
                    }
                    catch (HttpRequestException)
                    {
                    }
                    catch (IOException)
                    {
                    }
                    catch (TaskCanceledException)
                        when (!cancellationToken.IsCancellationRequested)
                    {
                    }

                    await Task.Delay(
                        TimeSpan.FromMilliseconds(100),
                        cancellationToken).ConfigureAwait(false);
                }

                throw new TimeoutException(
                    "Nested Docker daemon did not answer /_ping.");
            }
        }
    }
}
