using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

using Neotales.Oci.Distribution;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.E2E)]
    [Trait(ComposeTestTraits.LongRunning, "true")]
    [Trait(ComposeTestTraits.Requirement, ComposeTestTraits.DockerDaemon)]
    public sealed class ComposeOciArtifactE2ETests
    {
        [Fact]
        public async Task Isolated_registry_publishes_pulls_and_verifies_compose_artifact()
        {
            if (!OptInEnabled())
            {
                Assert.Skip(
                    "Set DOCKER_COMPOSE_OCI_E2E_TESTS=1 or DOCKER_COMPOSE_E2E_TESTS=1 to run the isolated registry Compose OCI artifact fixture.");
            }

            await using var registry = await StartRegistryAsync(
                TestContext.Current.CancellationToken);
            var address = $"{registry.Hostname}:{registry.GetMappedPublicPort(5000)}";
            await WaitForRegistryAsync(address, TestContext.Current.CancellationToken);

            var artifact = ComposeOciArtifactBuilder.Create(Project("""
                name: registryartifact
                services: { app: { image: alpine:3.22 } }
                """));
            var progress = new List<OciTransferProgress>();
            var reporter = new Progress<OciTransferProgress>(progress.Add);

            // Anonymous isolated registry. No credential provider and no
            // developer Docker config.
            using var distribution = new OciDistributionClient(new Uri($"http://{address}"));
            await ComposeOciArtifactRegistry.PublishAsync(
                distribution,
                "neotales/compose",
                "latest",
                artifact,
                TestContext.Current.CancellationToken,
                reporter);

            var digestReference = ComposeOciArtifactReference.Parse(
                $"oci://{address}/neotales/compose@{artifact.ManifestDigest}");
            var policy = new ComposeOciArtifactPolicy(
                new HashSet<string>(StringComparer.Ordinal) { address },
                new HashSet<string>(StringComparer.Ordinal) { "neotales/compose" });
            var pulled = await ComposeOciArtifactRegistry.PullAsync(distribution, digestReference, policy, TestContext.Current.CancellationToken);

            Assert.Equal(artifact.ManifestDigest, pulled.ManifestDigest);
            Assert.Equal(artifact.ConfigDigest, pulled.ConfigDigest);
            Assert.Equal(artifact.LayerDigest, pulled.LayerDigest);
            Assert.Equal(artifact.Config, pulled.Config);
            Assert.Equal(artifact.Layer, pulled.Layer);
            Assert.Equal(artifact.Config, ComposeOciArtifactVerifier.Verify(pulled));
            Assert.NotEmpty(progress);
            Assert.All(
                progress,
                update =>
            {
                Assert.Equal("neotales/compose", update.Repository);
                Assert.False(LooksLikeSecret(update.Repository));
                Assert.False(LooksLikeSecret(update.Digest));
            });
        }

        private static bool OptInEnabled()
        {
            return Flag("DOCKER_COMPOSE_OCI_E2E_TESTS")
                || Flag("DOCKER_COMPOSE_E2E_TESTS");
        }

        private static bool Flag(string name)
        {
            return string.Equals(Environment.GetEnvironmentVariable(name), "1", StringComparison.Ordinal);
        }

        private static bool LooksLikeSecret(string value)
        {
            return value.Contains("password", StringComparison.OrdinalIgnoreCase)
                || value.Contains("token", StringComparison.OrdinalIgnoreCase)
                || value.Contains("secret", StringComparison.OrdinalIgnoreCase)
                || value.Contains("authorization", StringComparison.OrdinalIgnoreCase)
                || value.Contains("bearer ", StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<IContainer> StartRegistryAsync(
            CancellationToken cancellationToken)
        {
            var container = new ContainerBuilder("registry:3")
                .WithPortBinding(5000, true)
                .WithWaitStrategy(
                    Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(5000))
                .Build();
            await container.StartAsync(cancellationToken).ConfigureAwait(false);
            return container;
        }

        private static async Task WaitForRegistryAsync(string address, CancellationToken cancellationToken)
        {
            using var http = new HttpClient();
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    using var response = await http.GetAsync($"http://{address}/v2/", cancellationToken);
                    if (response.IsSuccessStatusCode)
                        return;
                }
                catch (HttpRequestException)
                {
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }

            throw new TimeoutException(
                $"Isolated registry '{address}' did not become ready.");
        }

        private static ComposeProject Project(string yaml)
        {
            var options = new ComposeResolveOptions { ProjectName = "artifact" };
            return ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(yaml)], options), options);
        }
    }
}
