using System.Diagnostics;
using System.Text.Json;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Xunit;

namespace Neotales.Docker.Cli.E2E
{
    [Trait("Kind", "E2E")]
    [Trait("LongRunning", "true")]
    [Trait("Requirement", "DockerDaemon")]
    public sealed class SwarmCliE2ETests
    {
        [Fact]
        public async Task Ndocker_swarm_lifecycle_uses_a_remote_dind_endpoint()
        {
            if (!string.Equals(
                    Environment.GetEnvironmentVariable("NDOCKER_CLI_E2E_TESTS"),
                    "1",
                    StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set NDOCKER_CLI_E2E_TESTS=1 to run the ndocker Swarm E2E test.");
            }

            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            await using var fixture = await SwarmDockerFixture.StartAsync(
                cancellationToken);
            string host = fixture.Host;
            string stackDirectory = Directory.CreateTempSubdirectory(
                "ndocker-cli-stack-").FullName;
            string composeFile = Path.Combine(stackDirectory, "compose.yaml");
            string serviceName = $"ndocker-clie2e-{Guid.NewGuid():N}";
            string projectName = $"ndockerclie2e{Guid.NewGuid():N}";
            bool swarmInitialized = false;
            bool serviceNeedsRemoval = false;
            bool stackNeedsRemoval = false;

            try
            {
                await RunNdockerSuccessfullyAsync(
                    ["pull", "--host", host, "alpine:3.22"],
                    cancellationToken);

                await RunNdockerSuccessfullyAsync(
                    [
                        "swarm",
                        "init",
                        "--host",
                        host,
                        "--listen-addr",
                        "0.0.0.0:2377",
                        "--advertise-addr",
                        "127.0.0.1",
                    ],
                    cancellationToken);
                swarmInitialized = true;

                string inspectOutput = await RunNdockerSuccessfullyAsync(
                    ["swarm", "inspect", "--host", host],
                    cancellationToken);
                Assert.Contains("JoinTokens", inspectOutput, StringComparison.Ordinal);
                using JsonDocument inspect = JsonDocument.Parse(inspectOutput);
                Assert.True(inspect.RootElement.TryGetProperty("JoinTokens", out _));

                await RunNdockerSuccessfullyAsync(
                    ["node", "ls", "--host", host],
                    cancellationToken);

                await RunNdockerSuccessfullyAsync(
                    [
                        "service",
                        "create",
                        "--host",
                        host,
                        "--name",
                        serviceName,
                        "--replicas",
                        "1",
                        "alpine:3.22",
                        "sleep",
                        "30",
                    ],
                    cancellationToken);
                serviceNeedsRemoval = true;
                string serviceList = await RunNdockerSuccessfullyAsync(
                    ["service", "ls", "--host", host],
                    cancellationToken);
                Assert.Contains(serviceName, serviceList, StringComparison.Ordinal);
                await RunNdockerSuccessfullyAsync(
                    ["service", "rm", "--host", host, serviceName],
                    cancellationToken);
                serviceNeedsRemoval = false;

                string compose = """
                    services:
                      app:
                        image: alpine:3.22
                        command: [sleep, "30"]
                        deploy:
                          replicas: 1
                    """;
                await File.WriteAllTextAsync(
                    composeFile,
                    compose,
                    cancellationToken);
                await RunNdockerSuccessfullyAsync(
                    [
                        "stack",
                        "deploy",
                        "--host",
                        host,
                        "--file",
                        composeFile,
                        "--project-name",
                        projectName,
                    ],
                    cancellationToken);
                stackNeedsRemoval = true;
                string stackList = await RunNdockerSuccessfullyAsync(
                    ["stack", "ls", "--host", host],
                    cancellationToken);
                Assert.Contains(projectName, stackList, StringComparison.Ordinal);
                await RunNdockerSuccessfullyAsync(
                    ["stack", "rm", "--host", host, projectName],
                    cancellationToken);
                stackNeedsRemoval = false;
            }
            finally
            {
                try
                {
                    if (serviceNeedsRemoval)
                    {
                        await RunNdockerSuccessfullyAsync(
                            ["service", "rm", "--host", host, serviceName],
                            CancellationToken.None);
                    }
                }
                finally
                {
                    try
                    {
                        if (stackNeedsRemoval)
                        {
                            await RunNdockerSuccessfullyAsync(
                                ["stack", "rm", "--host", host, projectName],
                                CancellationToken.None);
                        }
                    }
                    finally
                    {
                        if (swarmInitialized)
                        {
                            await RunNdockerSuccessfullyAsync(
                                ["swarm", "leave", "--host", host, "--force"],
                                CancellationToken.None);
                        }

                        if (Directory.Exists(stackDirectory))
                            Directory.Delete(stackDirectory, true);
                    }
                }
            }
        }

        private static async Task<string> RunNdockerSuccessfullyAsync(
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken)
        {
            (int exitCode, string output, string error) =
                await RunNdockerAsync(arguments, cancellationToken)
                    .ConfigureAwait(false);
            string message = $"ndocker exited with {exitCode}.{Environment.NewLine}"
                + $"{error}{Environment.NewLine}{output}";
            Assert.True(exitCode == 0, message);
            return output;
        }

        private static async Task<(int exitCode, string output, string error)> RunNdockerAsync(
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken)
        {
            string executable = Path.Combine(
                AppContext.BaseDirectory,
                OperatingSystem.IsWindows() ? "ndocker.exe" : "ndocker");
            ProcessStartInfo startInfo = new(executable)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start ndocker.");
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync(
                cancellationToken);
            Task<string> errorTask = process.StandardError.ReadToEndAsync(
                cancellationToken);
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
                throw;
            }

            return (
                process.ExitCode,
                await outputTask.ConfigureAwait(false),
                await errorTask.ConfigureAwait(false));
        }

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
