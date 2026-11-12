using System.Diagnostics;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Xunit;

namespace Neotales.Docker.Cli.E2E
{
    [Trait("Kind", "E2E")]
    [Trait("LongRunning", "true")]
    [Trait("Requirement", "DockerDaemon")]
    public sealed class ContainerCliE2ETests
    {
        [Fact]
        public async Task Container_lifecycle_uses_only_the_nested_daemon()
        {
            if (!string.Equals(
                Environment.GetEnvironmentVariable("NDOCKER_CLI_E2E_TESTS"),
                "1",
                StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set NDOCKER_CLI_E2E_TESTS=1 to run the isolated ndocker CLI fixture.");
            }

            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            await using NestedDockerFixture fixture =
                await NestedDockerFixture.StartAsync(cancellationToken);
            string containerName = $"ndocker-cli-e2e-{Guid.NewGuid():N}";

            try
            {
                NdockerResult pull = await RunNdockerAsync(
                    fixture.Host,
                    "pull",
                    cancellationToken,
                    "alpine:3.22");
                AssertSucceeded(pull, "pull alpine:3.22");

                NdockerResult run = await RunNdockerAsync(
                    fixture.Host,
                    "run",
                    cancellationToken,
                    "--detach",
                    "--name",
                    containerName,
                    "alpine:3.22",
                    "sleep",
                    "120");
                AssertSucceeded(run, $"run {containerName}");

                NdockerResult running = await RunNdockerAsync(
                    fixture.Host,
                    "ps",
                    cancellationToken);
                AssertSucceeded(running, "ps");
                Assert.Contains(
                    containerName,
                    running.StandardOutput,
                    StringComparison.Ordinal);

                NdockerResult logs = await RunNdockerAsync(
                    fixture.Host,
                    "logs",
                    cancellationToken,
                    containerName);
                AssertSucceeded(logs, $"logs {containerName}");

                NdockerResult exec = await RunNdockerAsync(
                    fixture.Host,
                    "exec",
                    cancellationToken,
                    containerName,
                    "echo",
                    "cli-e2e-ok");
                AssertSucceeded(exec, $"exec {containerName}");
                Assert.Contains("cli-e2e-ok", exec.StandardOutput, StringComparison.Ordinal);

                NdockerResult stop = await RunNdockerAsync(
                    fixture.Host,
                    "stop",
                    cancellationToken,
                    containerName);
                AssertSucceeded(stop, $"stop {containerName}");

                NdockerResult start = await RunNdockerAsync(
                    fixture.Host,
                    "start",
                    cancellationToken,
                    containerName);
                AssertSucceeded(start, $"start {containerName}");

                NdockerResult remove = await RunNdockerAsync(
                    fixture.Host,
                    "rm",
                    cancellationToken,
                    "--force",
                    containerName);
                AssertSucceeded(remove, $"rm --force {containerName}");

                NdockerResult remaining = await RunNdockerAsync(
                    fixture.Host,
                    "ps",
                    cancellationToken);
                AssertSucceeded(remaining, "ps after removal");
                Assert.DoesNotContain(
                    containerName,
                    remaining.StandardOutput,
                    StringComparison.Ordinal);
            }
            finally
            {
                await TryRemoveContainerAsync(fixture.Host, containerName);
            }
        }

        private static async Task<NdockerResult> RunNdockerAsync(
            string host,
            string command,
            CancellationToken cancellationToken,
            params string[] arguments)
        {
            string fileName = Path.Combine(
                AppContext.BaseDirectory,
                OperatingSystem.IsWindows() ? "ndocker.exe" : "ndocker");
            ProcessStartInfo start = new(fileName)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(command);
            start.ArgumentList.Add("--host");
            start.ArgumentList.Add(host);
            foreach (string argument in arguments)
                start.ArgumentList.Add(argument);

            using Process process = Process.Start(start)
                ?? throw new InvalidOperationException("Could not start the ndocker apphost.");
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            return new NdockerResult(
                process.ExitCode,
                await outputTask.ConfigureAwait(false),
                await errorTask.ConfigureAwait(false));
        }

        private static void AssertSucceeded(NdockerResult result, string command)
        {
            string message =
                $"ndocker {command} exited with {result.ExitCode}."
                    + Environment.NewLine
                    + result.StandardError
                    + result.StandardOutput;
            Assert.True(result.ExitCode == 0, message);
        }

        private static async Task TryRemoveContainerAsync(
            string host,
            string containerName)
        {
            try
            {
                await RunNdockerAsync(
                    host,
                    "rm",
                    CancellationToken.None,
                    "--force",
                    containerName).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        private sealed class NestedDockerFixture : IAsyncDisposable
        {
            private readonly IContainer container;
            private readonly string host;

            public static async Task<NestedDockerFixture> StartAsync(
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
                    return new NestedDockerFixture(container, host);
                }
                catch
                {
                    await container.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }

            public string Host
                => this.host;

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

            private NestedDockerFixture(IContainer container, string host)
            {
                this.container = container;
                this.host = host;
            }
        }

        private sealed record NdockerResult(
            int ExitCode,
            string StandardOutput,
            string StandardError);
    }
}
