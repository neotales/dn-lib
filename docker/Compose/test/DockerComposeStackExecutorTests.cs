using System.Text.Json;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class DockerComposeStackExecutorTests
    {
        [Fact]
        public async Task Deploy_creates_stack_resources_before_services()
        {
            const string yaml = """
                version: "3.8"
                name: demo
                configs:
                  app_config:
                    content: hello
                secrets:
                  app_secret:
                    content: hidden
                networks:
                  backplane: {}
                services:
                  web:
                    image: example/web
                    networks:
                      - backplane
                    configs:
                      - app_config
                    secrets:
                      - app_secret
                    deploy:
                      replicas: 2
                """;
            var document = ComposeDocument.Parse(yaml, "compose.yaml");
            var project = Project(document);
            var engine = new RecordingStackEngine();
            var executor = new DockerComposeStackExecutor(engine);

            var results = await executor.DeployAsync(
                document,
                project,
                Capabilities(),
                new ComposeSwarmExecutionOptions { Enabled = true },
                new ComposeMaterializationPolicy { AllowLocalSecrets = true },
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(["demo_backplane"], engine.NetworksCreated);
            Assert.Equal(["demo_app_config"], engine.ConfigsCreated.Select(config => config.Name));
            Assert.Equal(["demo_app_secret"], engine.SecretsCreated.Select(secret => secret.Name));
            var created = Assert.Single(engine.ServicesCreated);
            Assert.Equal("demo_web", created.Name);
            Assert.Equal("demo_app_config-id", ConfigId(created.TaskTemplate, "Configs"));
            Assert.Equal("demo_app_secret-id", ConfigId(created.TaskTemplate, "Secrets"));
            Assert.Equal("demo_backplane", created.Networks!.Value[0].GetProperty("Target").GetString());
            Assert.Equal("service-1", Assert.Single(results).Id);
        }

        [Fact]
        public async Task Deploy_updates_existing_stack_service_and_prunes_removed_services()
        {
            const string yaml = """
                version: "3.8"
                name: demo
                services:
                  web:
                    image: example/web
                    deploy:
                      replicas: 1
                """;
            var document = ComposeDocument.Parse(yaml, "compose.yaml");
            var project = Project(document);
            var engine = new RecordingStackEngine();
            engine.Services.Add(Service("old-id", "demo_web", 7));
            engine.Services.Add(Service("gone-id", "demo_gone", 9));
            var executor = new DockerComposeStackExecutor(engine);

            var results = await executor.DeployAsync(
                document,
                project,
                Capabilities(),
                new ComposeSwarmExecutionOptions { Enabled = true },
                new ComposeMaterializationPolicy(),
                prune: true,
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.Empty(engine.ServicesCreated);
            Assert.Equal("old-id", engine.UpdatedId);
            Assert.Equal(7, engine.UpdatedVersion);
            Assert.Equal(["gone-id"], engine.ServicesRemoved);
            Assert.Equal("old-id", Assert.Single(results).Id);
        }

        private static string ConfigId(JsonElement? taskTemplate, string property)
        {
            return taskTemplate!.Value
                .GetProperty("ContainerSpec")
                .GetProperty(property)[0]
                .GetProperty(property == "Configs" ? "ConfigID" : "SecretID")
                .GetString()!;
        }

        private static SwarmServiceResponse Service(string id, string name, long version)
        {
            return new SwarmServiceResponse
            {
                Id = id,
                Version = new DockerResourceVersion { Index = version },
                Specification = JsonSerializer.SerializeToElement(new
                {
                    Name = name,
                    Labels = new Dictionary<string, string>
                    {
                        ["com.docker.stack.namespace"] = "demo",
                    },
                }),
            };
        }

        private static ComposeProject Project(ComposeDocument document)
        {
            var options = new ComposeResolveOptions
            {
                EnableSwarmDeploy = true,
            };
            return ComposeProject.Resolve(ComposeResolver.Resolve([document], options), options);
        }

        private static ComposeDockerCapabilities Capabilities()
            => new(new Version(1, 56), new Version(1, 24), "29.0.0", true, "swarm-id", true, "active");

        private sealed class RecordingStackEngine : IComposeSwarmEngine
        {
            public List<string> NetworksCreated { get; } = [];

            public List<ConfigCreateParameters> ConfigsCreated { get; } = [];

            public List<SecretCreateParameters> SecretsCreated { get; } = [];

            public List<SwarmServiceCreateParameters> ServicesCreated { get; } = [];

            public List<SwarmServiceResponse> Services { get; } = [];

            public List<string> ServicesRemoved { get; } = [];

            public string? UpdatedId
            {
                get; private set;
            }

            public long? UpdatedVersion
            {
                get; private set;
            }

            public Task<IList<NetworkResponse>> ListNetworksAsync(NetworkListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<NetworkResponse>>([]);

            public Task<NetworkCreateResponse> CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken = default)
            {
                this.NetworksCreated.Add(parameters.Name);
                return Task.FromResult(new NetworkCreateResponse { Id = parameters.Name });
            }

            public Task<IList<ConfigResponse>> ListConfigsAsync(ConfigListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<ConfigResponse>>([]);

            public Task<ConfigCreateResponse> CreateConfigAsync(ConfigCreateParameters parameters, CancellationToken cancellationToken = default)
            {
                this.ConfigsCreated.Add(parameters);
                return Task.FromResult(new ConfigCreateResponse { Id = $"{parameters.Name}-id" });
            }

            public Task<IList<SecretResponse>> ListSecretsAsync(SecretListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<SecretResponse>>([]);

            public Task<SecretCreateResponse> CreateSecretAsync(SecretCreateParameters parameters, CancellationToken cancellationToken = default)
            {
                this.SecretsCreated.Add(parameters);
                return Task.FromResult(new SecretCreateResponse { Id = $"{parameters.Name}-id" });
            }

            public Task<SwarmServiceCreateResponse> CreateServiceAsync(SwarmServiceCreateParameters parameters, CancellationToken cancellationToken = default)
            {
                this.ServicesCreated.Add(parameters);
                return Task.FromResult(new SwarmServiceCreateResponse { Id = $"service-{this.ServicesCreated.Count}" });
            }

            public Task<SwarmServiceResponse> InspectServiceAsync(string id, CancellationToken cancellationToken = default)
                => Task.FromResult(this.Services.Single(service => service.Id == id));

            public Task<IList<SwarmServiceResponse>> ListServicesAsync(SwarmServiceListParameters? parameters = null, CancellationToken cancellationToken = default)
                => Task.FromResult<IList<SwarmServiceResponse>>(this.Services);

            public Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
                string id,
                long version,
                SwarmServiceCreateParameters parameters,
                CancellationToken cancellationToken = default)
            {
                this.UpdatedId = id;
                this.UpdatedVersion = version;
                return Task.FromResult(new SwarmServiceUpdateResponse());
            }

            public IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(
                string id,
                ContainerLogsParameters parameters,
                CancellationToken cancellationToken = default)
                => AsyncEnumerable.Empty<ContainerLogFrame>();

            public Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default)
            {
                this.ServicesRemoved.Add(id);
                return Task.CompletedTask;
            }
        }
    }
}
