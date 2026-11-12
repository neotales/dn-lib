using System.Diagnostics;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Xunit;

namespace Neotales.Docker.Cli.E2E
{
    [Trait("Kind", "E2E")]
    [Trait("LongRunning", "true")]
    [Trait("Requirement", "DockerDaemon")]
    public sealed class ComposeCliE2ETests
    {
        [Fact]
        public async Task Compose_config_up_ps_logs_and_down_run_against_one_dind_daemon()
        {
            RequireOptIn();

            string projectDirectory = Directory.CreateTempSubdirectory(
                "ndocker-compose-e2e-").FullName;
            string projectName = $"composee2e{Guid.NewGuid():N}";
            try
            {
                string composeYaml =
                    """
                    services:
                      sleeper:
                        image: alpine:3.22
                        command: ["sh", "-c", "sleep 300"]
                    """;
                await File.WriteAllTextAsync(
                    Path.Combine(projectDirectory, "compose.yaml"),
                    composeYaml,
                    TestContext.Current.CancellationToken);
                await using var fixture = await SwarmDockerFixture.StartAsync(
                    TestContext.Current.CancellationToken);
                bool downCompleted = false;
                try
                {
                    ProcessResult config = await RunAsync(
                        [
                            "compose",
                            "--host",
                            fixture.Host,
                            "--project-name",
                            projectName,
                            "--project-directory",
                            projectDirectory,
                            "config",
                        ],
                        TestContext.Current.CancellationToken);
                    AssertSucceeded(config);
                    Assert.Contains(
                        "sleeper",
                        config.StandardOutput,
                        StringComparison.Ordinal);
                    Assert.Contains(
                        "alpine:3.22",
                        config.StandardOutput,
                        StringComparison.Ordinal);

                    ProcessResult up = await RunAsync(
                        [
                            "compose",
                            "--host",
                            fixture.Host,
                            "--project-name",
                            projectName,
                            "--project-directory",
                            projectDirectory,
                            "up",
                            "--detach",
                        ],
                        TestContext.Current.CancellationToken);
                    AssertSucceeded(up);

                    ProcessResult ps = await RunAsync(
                        [
                            "compose",
                            "--host",
                            fixture.Host,
                            "--project-name",
                            projectName,
                            "--project-directory",
                            projectDirectory,
                            "ps",
                        ],
                        TestContext.Current.CancellationToken);
                    AssertSucceeded(ps);
                    Assert.Contains("sleeper", ps.StandardOutput, StringComparison.Ordinal);

                    ProcessResult logs = await RunAsync(
                        [
                            "compose",
                            "--host",
                            fixture.Host,
                            "--project-name",
                            projectName,
                            "--project-directory",
                            projectDirectory,
                            "logs",
                        ],
                        TestContext.Current.CancellationToken);
                    AssertSucceeded(logs);

                    ProcessResult down = await RunAsync(
                        [
                            "compose",
                            "--host",
                            fixture.Host,
                            "--project-name",
                            projectName,
                            "--project-directory",
                            projectDirectory,
                            "down",
                        ],
                        TestContext.Current.CancellationToken);
                    AssertSucceeded(down);
                    downCompleted = true;
                }
                finally
                {
                    if (!downCompleted)
                    {
                        ProcessResult cleanup = await RunAsync(
                            [
                                "compose",
                                "--host",
                                fixture.Host,
                                "--project-name",
                                projectName,
                                "--project-directory",
                                projectDirectory,
                                "down",
                            ],
                            CancellationToken.None);
                        AssertSucceeded(cleanup);
                    }
                }
            }
            finally
            {
                if (Directory.Exists(projectDirectory))
                    Directory.Delete(projectDirectory, true);
            }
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
