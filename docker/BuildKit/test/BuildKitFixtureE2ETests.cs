using System.Net;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;

namespace Neotales.Docker.BuildKit.Tests
{

    [Trait(BuildKitTestTraits.Kind, BuildKitTestTraits.E2E)]
    [Trait(BuildKitTestTraits.LongRunning, "true")]
    [Trait(BuildKitTestTraits.Platform, BuildKitTestTraits.Linux)]
    [Trait(BuildKitTestTraits.Requirement, BuildKitTestTraits.DockerDaemon)]
    public sealed class BuildKitFixtureE2ETests
    {
        [Fact]
        public async Task Disposable_buildkit_and_registry_probe_without_a_developer_builder()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_BUILDKIT_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_BUILDKIT_E2E_TESTS=1 to run the disposable BuildKit and registry fixture.");

            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The disposable BuildKit fixture requires Linux.");

            await using var fixture = await BuildKitFixture.StartAsync(TestContext.Current.CancellationToken);
            await using var client = BuildKitClient.Connect(fixture.BuildKitEndpoint);

            var capability = await ProbeUntilReadyAsync(client, TestContext.Current.CancellationToken);
            Assert.Contains("buildkit", capability.Package, StringComparison.OrdinalIgnoreCase);
            Assert.False(string.IsNullOrWhiteSpace(capability.Version));

            await using var session = await client.OpenSessionAsync(cancellationToken: TestContext.Current.CancellationToken);
            await Task.Delay(TimeSpan.FromSeconds(12), TestContext.Current.CancellationToken);
            Assert.False(session.Completion.IsCompleted);

            var files = BuildKitLocalFiles.Dockerfile("FROM scratch\n");
            await using var build = await client.OpenSessionAsync(
                new()
                {
                    Files = files
                },
                TestContext.Current.CancellationToken);
            var solved = await client.SolveDockerfileAsync(build, cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(string.IsNullOrWhiteSpace(solved.Reference));
            Assert.False(build.Completion.IsCompleted);

            await session.DisposeAsync();
            await session.Completion.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var after = await client.ProbeAsync(TestContext.Current.CancellationToken);
            Assert.Equal(capability.Version, after.Version);
            Assert.Equal(HttpStatusCode.OK, await fixture.RegistryStatusAsync(TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Disposable_buildkit_exports_a_docker_tar_over_the_session()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("DOCKER_BUILDKIT_E2E_TESTS"), "1", StringComparison.Ordinal))
                Assert.Skip("Set DOCKER_BUILDKIT_E2E_TESTS=1 to run the disposable BuildKit and registry fixture.");

            Assert.SkipWhen(!OperatingSystem.IsLinux(), "The disposable BuildKit fixture requires Linux.");

            await using var fixture = await BuildKitFixture.StartAsync(
                TestContext.Current.CancellationToken);
            await using var client = BuildKitClient.Connect(fixture.BuildKitEndpoint);
            await ProbeUntilReadyAsync(client, TestContext.Current.CancellationToken);
            var capture = new BuildKitExportCapture();
            var files = BuildKitLocalFiles.Dockerfile("FROM scratch\nCOPY data.txt /\n");
            files.Add("context", "data.txt", "payload"u8.ToArray());
            var options = new BuildKitSessionOptions
            {
                Files = files,
                ExportCapture = capture,
            };
            await using var session = await client.OpenSessionAsync(
                options,
                TestContext.Current.CancellationToken);
            var solveOptions = new BuildKitSolveOptions
            {
                ImageExports = [BuildKitImageExport.Docker("app:e2e")],
            };

            var solved = await client.SolveDockerfileAsync(
                session,
                solveOptions,
                TestContext.Current.CancellationToken);
            var archive = capture.GetArchive();

            Assert.False(string.IsNullOrWhiteSpace(solved.Reference));
            Assert.Contains(
                "containerimage.digest",
                solved.ExporterResponse.Keys,
                StringComparer.Ordinal);
            Assert.True(archive.Length > 0, "The docker exporter sent an empty archive.");
            Assert.False(session.Completion.IsCompleted);
        }

        private static async Task<BuildKitCapability> ProbeUntilReadyAsync(BuildKitClient client, CancellationToken cancellationToken)
        {
            Exception? last = null;
            for (var attempt = 0; attempt < 50; attempt++)
            {
                try
                {
                    return await client.ProbeAsync(cancellationToken);
                }
                catch (BuildKitException exception)
                {
                    last = exception;
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                }
            }

            throw new TimeoutException($"Disposable buildkitd did not answer Info. {last?.Message}");
        }

        private sealed class BuildKitFixture : IAsyncDisposable
        {
            private readonly INetwork network;

            private readonly IContainer buildkit;

            private readonly IContainer registry;

            private readonly HttpClient http = new();

            private BuildKitFixture(INetwork network, IContainer buildkit, IContainer registry, BuildKitEndpoint endpoint)
            {
                this.network = network;
                this.buildkit = buildkit;
                this.registry = registry;
                this.BuildKitEndpoint = endpoint;
            }

            async ValueTask IAsyncDisposable.DisposeAsync()
            {
                this.http.Dispose();
                await this.registry.DisposeAsync();
                await this.buildkit.DisposeAsync();
                await this.network.DisposeAsync();
            }

            internal BuildKitEndpoint BuildKitEndpoint
            {
                get;
            }

            internal static async Task<BuildKitFixture> StartAsync(CancellationToken cancellationToken)
            {
                var network = new NetworkBuilder().Build();
                await network.CreateAsync(cancellationToken);
                var buildkit = new ContainerBuilder("moby/buildkit:v0.23.2")
                    .WithPrivileged(true)
                    .WithNetwork(network)
                    .WithNetworkAliases("buildkit")
                    .WithCommand("--addr", "tcp://0.0.0.0:1234")
                    .WithPortBinding(1234, true)
                    .Build();
                var registry = new ContainerBuilder("registry:3")
                    .WithNetwork(network)
                    .WithNetworkAliases("registry")
                    .WithPortBinding(5000, true)
                    .Build();
                try
                {
                    await buildkit.StartAsync(cancellationToken);
                    await registry.StartAsync(cancellationToken);
                    var endpoint = BuildKitEndpoint.Parse($"tcp://127.0.0.1:{buildkit.GetMappedPublicPort(1234)}");
                    return new BuildKitFixture(network, buildkit, registry, endpoint);
                }
                catch
                {
                    await registry.DisposeAsync();
                    await buildkit.DisposeAsync();
                    await network.DisposeAsync();
                    throw;
                }
            }

            internal async Task<HttpStatusCode> RegistryStatusAsync(CancellationToken cancellationToken)
            {
                var port = this.registry.GetMappedPublicPort(5000);
                for (var attempt = 0; attempt < 50; attempt++)
                {
                    try
                    {
                        var response = await this.http.GetAsync(new Uri($"http://127.0.0.1:{port}/v2/"), cancellationToken);
                        if (response.StatusCode == HttpStatusCode.OK)
                            return response.StatusCode;
                    }
                    catch (HttpRequestException)
                    {
                    }

                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                }

                throw new TimeoutException("Disposable registry did not answer /v2/.");
            }
        }
    }
}
