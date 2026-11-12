using System.Diagnostics;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Neotales.Docker.Cli.E2E
{
    [Trait("Kind", "E2E")]
    [Trait("LongRunning", "true")]
    [Trait("Requirement", "DockerDaemon")]
    public sealed class EngineCliE2ETests
    {
        [Fact]
        public async Task Engine_commands_connect_to_the_isolated_dind_daemon()
        {
            string skipMessage =
                "Set NDOCKER_CLI_E2E_TESTS=1 to run the ndocker CLI E2E fixture.";
            if (!string.Equals(
                Environment.GetEnvironmentVariable("NDOCKER_CLI_E2E_TESTS"),
                "1",
                StringComparison.Ordinal))
            {
                Assert.Skip(skipMessage);
            }

            await using var fixture = await DindDockerFixture.StartAsync(
                TestContext.Current.CancellationToken);
            string host = fixture.Host;
            string[] commands = ["version", "info", "ping", "ps", "images"];

            foreach (string command in commands)
            {
                ProcessResult result = await RunNdockerAsync(
                    command,
                    host,
                    TestContext.Current.CancellationToken);
                Assert.Equal(0, result.ExitCode);
                if (command is "version" or "info" or "ping")
                    Assert.False(string.IsNullOrWhiteSpace(result.Output));
            }
        }

        private static async Task<ProcessResult> RunNdockerAsync(
            string command,
            string host,
            CancellationToken cancellationToken)
        {
            string executableName = OperatingSystem.IsWindows()
                ? "ndocker.exe"
                : "ndocker";
            string executable = Path.Combine(AppContext.BaseDirectory, executableName);
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add(command);
            startInfo.ArgumentList.Add("--host");
            startInfo.ArgumentList.Add(host);

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException(
                    $"Unable to start the ndocker apphost at '{executable}'.");
            Task<string> output = process.StandardOutput.ReadToEndAsync(
                cancellationToken);
            Task<string> error = process.StandardError.ReadToEndAsync(
                cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            return new(
                process.ExitCode,
                await output.ConfigureAwait(false),
                await error.ConfigureAwait(false));
        }

        private sealed record ProcessResult(
            int ExitCode,
            string Output,
            string Error);

        private sealed class DindDockerFixture : IAsyncDisposable
        {
            private readonly IContainer container;

            public DindDockerFixture(IContainer container, string host)
            {
                this.container = container;
                this.Host = host;
            }

            public string Host
            {
                get;
            }

            public async ValueTask DisposeAsync()
            {
                await this.container.DisposeAsync().ConfigureAwait(false);
            }

            internal static async Task<DindDockerFixture> StartAsync(
                CancellationToken cancellationToken)
            {
                var container = new ContainerBuilder("docker:29-dind")
                    .WithPrivileged(true)
                    .WithEntrypoint("dockerd")
                    .WithCommand(
                        "--host=tcp://0.0.0.0:2375",
                        "--tls=false")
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
