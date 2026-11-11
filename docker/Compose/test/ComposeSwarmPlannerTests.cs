namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeSwarmPlannerTests
    {
        [Fact]
        public void Create_requires_opt_in_capability_and_rejects_local_only_features()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine:3.22
                    container_name: local-name
                """);
            var active = ManagerCapabilities();

            Assert.Throws<DockerConfigurationException>(() =>
                ComposeSwarmPlanner.Create(project, active, new ComposeSwarmExecutionOptions()));
            Assert.Throws<DockerConfigurationException>(() =>
                ComposeSwarmPlanner.Create(project, active, new ComposeSwarmExecutionOptions { Enabled = true }));
            Assert.Throws<DockerConfigurationException>(() =>
                ComposeSwarmPlanner.Create(
                    Project("services: { app: { image: alpine } }"),
                    active with
                    {
                        SwarmAvailable = false,
                        SwarmManager = false,
                    },
                    new ComposeSwarmExecutionOptions { Enabled = true }));
            Assert.Throws<DockerConfigurationException>(() =>
                ComposeSwarmPlanner.Create(
                    Project("services: { app: { image: alpine } }"),
                    active with
                    {
                        SwarmManager = false,
                    },
                    new ComposeSwarmExecutionOptions { Enabled = true }));
        }

        [Fact]
        public void Create_maps_image_service_to_a_labeled_swarm_service_plan()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine:3.22
                    command: [sleep, "30"]
                    environment: [LOG_LEVEL=info]
                    scale: 2
                """);
            var capabilities = ManagerCapabilities();

            var plan = ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true });

            var service = Assert.Single(plan.Services);
            Assert.Equal("demo_app", service.Parameters.Name);
            Assert.Equal("swarm", service.Parameters.Labels!["com.neotales.compose.execution-mode"]);
            Assert.Equal("alpine:3.22", service.Parameters.TaskTemplate!.Value.GetProperty("ContainerSpec").GetProperty("Image").GetString());
            Assert.Equal(2, service.Parameters.Mode!.Value.GetProperty("Replicated").GetProperty("Replicas").GetInt32());
        }

        [Fact]
        public void Create_uses_deploy_replicas_only_when_swarm_deploy_parsing_is_explicitly_enabled()
        {
            var project = Project(
                """
                services:
                  app:
                    image: alpine:3.22
                    deploy:
                      replicas: 3
                      endpoint_mode: dnsrr
                      update_config:
                        parallelism: 2
                        delay: 10s
                        failure_action: rollback
                        monitor: 5s
                        max_failure_ratio: 0.2
                        order: start-first
                      rollback_config:
                        parallelism: 1
                        delay: 1s
                        failure_action: pause
                        order: stop-first
                """,
                new ComposeResolveOptions { EnableSwarmDeploy = true, ValidationMode = ComposeValidationMode.Strict });
            var capabilities = ManagerCapabilities();

            var plan = ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true });

            Assert.Equal(3, Assert.Single(plan.Services).Parameters.Mode!.Value.GetProperty("Replicated").GetProperty("Replicas").GetInt32());
            Assert.Equal("dnsrr", Assert.Single(plan.Services).Parameters.EndpointSpec!.Value.GetProperty("Mode").GetString());
            var update = Assert.Single(plan.Services).Parameters.UpdateConfig!.Value;
            Assert.Equal(2, update.GetProperty("Parallelism").GetInt32());
            Assert.Equal(10_000_000_000, update.GetProperty("Delay").GetInt64());
            Assert.Equal("rollback", update.GetProperty("FailureAction").GetString());
            Assert.Equal(5_000_000_000, update.GetProperty("Monitor").GetInt64());
            Assert.Equal(0.2, update.GetProperty("MaxFailureRatio").GetDouble());
            Assert.Equal("start-first", update.GetProperty("Order").GetString());
            var rollback = Assert.Single(plan.Services).Parameters.RollbackConfig!.Value;
            Assert.Equal(1, rollback.GetProperty("Parallelism").GetInt32());
            Assert.Equal(1_000_000_000, rollback.GetProperty("Delay").GetInt64());
            Assert.Equal("pause", rollback.GetProperty("FailureAction").GetString());
            Assert.Equal("stop-first", rollback.GetProperty("Order").GetString());
        }

        [Fact]
        public void Create_maps_only_external_configs_and_secrets_into_the_swarm_task_template()
        {
            var project = Project("""
                configs:
                  app-config: { external: true, name: shared-config }
                secrets:
                  app-secret: { external: true, name: shared-secret }
                services:
                  app:
                    image: alpine:3.22
                    configs: [{ source: app-config, target: /etc/app.conf }]
                    secrets: [{ source: app-secret, target: /run/secrets/app }]
                """);
            var capabilities = ManagerCapabilities();

            var template = Assert.Single(ComposeSwarmPlanner.Create(
                project,
                capabilities,
                new ComposeSwarmExecutionOptions
                {
                    Enabled = true,
                    ExternalConfigIds = new Dictionary<string, string> { ["shared-config"] = "config-id" },
                    ExternalSecretIds = new Dictionary<string, string> { ["shared-secret"] = "secret-id" },
                }).Services).Parameters.TaskTemplate!.Value.GetProperty("ContainerSpec");

            Assert.Equal("shared-config", template.GetProperty("Configs")[0].GetProperty("ConfigName").GetString());
            Assert.Equal("config-id", template.GetProperty("Configs")[0].GetProperty("ConfigID").GetString());
            Assert.Equal("/etc/app.conf", template.GetProperty("Configs")[0].GetProperty("File").GetProperty("Name").GetString());
            Assert.Equal("shared-secret", template.GetProperty("Secrets")[0].GetProperty("SecretName").GetString());
            Assert.Equal("secret-id", template.GetProperty("Secrets")[0].GetProperty("SecretID").GetString());
            Assert.Equal("/run/secrets/app", template.GetProperty("Secrets")[0].GetProperty("File").GetProperty("Name").GetString());
        }

        [Fact]
        public void Create_rejects_non_external_swarm_material_without_a_provisioning_authority()
        {
            var project = Project("""
                configs: { app-config: {} }
                services:
                  app: { image: alpine:3.22, configs: [app-config] }
                """);
            var capabilities = ManagerCapabilities();

            var error = Assert.Throws<DockerConfigurationException>(() => ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true }));

            Assert.Contains("external", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Create_requires_explicit_port_exposure_and_maps_vetted_endpoint_ports()
        {
            var project = Project("""
                services:
                  app:
                    image: alpine:3.22
                    ports: ["8080:80/tcp", "53/udp"]
                """);
            var capabilities = ManagerCapabilities();

            Assert.Throws<DockerConfigurationException>(() => ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true }));
            var ports = Assert.Single(ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true, AllowPublishedPorts = true }).Services).Parameters.EndpointSpec!.Value.GetProperty("Ports");

            Assert.Equal(8080, ports[0].GetProperty("PublishedPort").GetInt32());
            Assert.Equal(80, ports[0].GetProperty("TargetPort").GetInt32());
            Assert.Equal("tcp", ports[0].GetProperty("Protocol").GetString());
            Assert.False(ports[1].TryGetProperty("PublishedPort", out _));
            Assert.Equal(53, ports[1].GetProperty("TargetPort").GetInt32());
            Assert.Equal("udp", ports[1].GetProperty("Protocol").GetString());
        }

        [Fact]
        public void Create_maps_vetted_placement_constraints_to_the_task_template()
        {
            var project = Project(
                """
                services:
                  app:
                    image: alpine:3.22
                    deploy:
                      placement:
                        constraints: [node.role == manager, node.labels.region != west]
                """,
                new ComposeResolveOptions { EnableSwarmDeploy = true, ValidationMode = ComposeValidationMode.Strict });
            var capabilities = ManagerCapabilities();

            var constraints = Assert.Single(ComposeSwarmPlanner.Create(project, capabilities, new ComposeSwarmExecutionOptions { Enabled = true }).Services).Parameters.TaskTemplate!.Value.GetProperty("Placement").GetProperty("Constraints");

            Assert.Equal("node.role == manager", constraints[0].GetString());
            Assert.Equal("node.labels.region != west", constraints[1].GetString());
        }

        private static ComposeProject Project(string yaml, ComposeResolveOptions? options = null)
        {
            return ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(yaml)], options), options);
        }

        private static ComposeDockerCapabilities ManagerCapabilities()
        {
            return new ComposeDockerCapabilities(new Version(1, 56), new Version(1, 24), "29.0.0", true, "swarm-id", true, "active");
        }
    }
}
