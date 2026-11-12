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
    public sealed class ImageCliE2ETests
    {
        [Fact]
        public async Task Image_commands_pull_tag_list_history_inspect_and_remove()
        {
            if (!string.Equals(
                    Environment.GetEnvironmentVariable("NDOCKER_CLI_E2E_TESTS"),
                    "1",
                    StringComparison.Ordinal))
            {
                Assert.Skip(
                    "Set NDOCKER_CLI_E2E_TESTS=1 to run the ndocker image fixture.");
            }

            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            await using var fixture = await ImageDockerFixture.StartAsync(
                cancellationToken);
            string uniqueTag = $"ndocker-cli-e2e:{Guid.NewGuid():N}";

            NdockerResult pull = await RunNdockerAsync(
                [
                    "pull",
                    "--host",
                    fixture.Host,
                    "alpine:3.22",
                ],
                cancellationToken);
            AssertSucceeded(pull, "pull alpine:3.22");

            NdockerResult tag = await RunNdockerAsync(
                [
                    "tag",
                    "--host",
                    fixture.Host,
                    "alpine:3.22",
                    uniqueTag,
                ],
                cancellationToken);
            AssertSucceeded(tag, $"tag alpine:3.22 {uniqueTag}");

            NdockerResult images = await RunNdockerAsync(
                [
                    "images",
                    "--host",
                    fixture.Host,
                ],
                cancellationToken);
            AssertSucceeded(images, "images after tag");
            AssertListsImage(images.StandardOutput, uniqueTag);

            NdockerResult history = await RunNdockerAsync(
                [
                    "history",
                    "--host",
                    fixture.Host,
                    uniqueTag,
                ],
                cancellationToken);
            AssertSucceeded(history, $"history {uniqueTag}");

            NdockerResult inspect = await RunNdockerAsync(
                [
                    "inspect",
                    "image",
                    "--host",
                    fixture.Host,
                    uniqueTag,
                ],
                cancellationToken);
            AssertSucceeded(inspect, $"inspect image {uniqueTag}");
            using JsonDocument document = JsonDocument.Parse(inspect.StandardOutput);
            Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
            Assert.Equal(JsonValueKind.Object, document.RootElement[0].ValueKind);
            Assert.Contains(
                uniqueTag,
                inspect.StandardOutput,
                StringComparison.Ordinal);

            NdockerResult remove = await RunNdockerAsync(
                [
                    "rmi",
                    "--host",
                    fixture.Host,
                    uniqueTag,
                ],
                cancellationToken);
            AssertSucceeded(remove, $"rmi {uniqueTag}");

            NdockerResult remaining = await RunNdockerAsync(
                [
                    "images",
                    "--host",
                    fixture.Host,
                ],
                cancellationToken);
            AssertSucceeded(remaining, "images after removal");
            Assert.DoesNotContain(
                TagOf(uniqueTag),
                remaining.StandardOutput,
                StringComparison.Ordinal);
            AssertListsImage(remaining.StandardOutput, "alpine:3.22");
        }

        private static async Task<NdockerResult> RunNdockerAsync(
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken)
        {
            string executable = Path.Combine(
                AppContext.BaseDirectory,
                OperatingSystem.IsWindows() ? "ndocker.exe" : "ndocker");
            ProcessStartInfo start = new(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (string argument in arguments)
                start.ArgumentList.Add(argument);

            using Process process = Process.Start(start)
                ?? throw new InvalidOperationException(
                    $"Could not start the ndocker apphost at '{executable}'.");
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync(
                cancellationToken);
            Task<string> errorTask = process.StandardError.ReadToEndAsync(
                cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

            return new(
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

        private static void AssertListsImage(string output, string reference)
        {
            Assert.Contains(RepositoryOf(reference), output, StringComparison.Ordinal);
            Assert.Contains(TagOf(reference), output, StringComparison.Ordinal);
        }

        private static string RepositoryOf(string reference)
        {
            int colon = reference.LastIndexOf(':');
            if (colon <= 0)
                return reference;

            return reference[..colon];
        }

        private static string TagOf(string reference)
        {
            int colon = reference.LastIndexOf(':');
            if (colon <= 0 || colon == reference.Length - 1)
                return "latest";

            return reference[(colon + 1)..];
        }

        private sealed record NdockerResult(
            int ExitCode,
            string StandardOutput,
            string StandardError);

        private sealed class ImageDockerFixture : IAsyncDisposable
        {
            private readonly IContainer container;

            private readonly int port;

            public string Host
                => $"tcp://127.0.0.1:{this.port}";

            public async ValueTask DisposeAsync()
            {
                await this.container.DisposeAsync().ConfigureAwait(false);
            }

            internal ImageDockerFixture(IContainer container, int port)
            {
                this.container = container;
                this.port = port;
            }

            internal static async Task<ImageDockerFixture> StartAsync(
                CancellationToken cancellationToken)
            {
                IContainer container = new ContainerBuilder("docker:29-dind")
                    .WithPrivileged(true)
                    .WithPortBinding(2375, true)
                    .WithEntrypoint("dockerd")
                    .WithCommand("--host=tcp://0.0.0.0:2375", "--tls=false")
                    .Build();
                try
                {
                    await container.StartAsync(cancellationToken).ConfigureAwait(false);
                    int port = container.GetMappedPublicPort(2375);
                    await WaitForApiAsync(port, cancellationToken)
                        .ConfigureAwait(false);
                    return new ImageDockerFixture(container, port);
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
