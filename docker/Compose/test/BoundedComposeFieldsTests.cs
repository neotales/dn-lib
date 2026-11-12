namespace Neotales.Docker.Compose.Tests
{

    public sealed class BoundedComposeFieldsTests
    {
        [Fact]
        public void Resource_namespaces_are_parsed_and_rendered_without_silent_drops()
        {
            var project = Project("""
                services:
                  app:
                    image: alpine
                    blkio_config:
                      weight: 300
                      device_read_bps:
                        - path: /dev/sda
                          rate: 1024
                    credential_spec:
                      config: app-spec
                    device_cgroup_rules: ['c 1:3 mr']
                    cpu_count: 2
                    cpu_percent: 50
                    cpu_rt_period: 1000000
                    cpu_rt_runtime: 500000
                    cgroup: /compose/app
                    storage_opt: { size: 10G }
                    memswap_limit: 128m
                    mem_swappiness: 25
                """);

            var service = project.Services["app"];
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Code == "CP3024");
            Assert.Equal(300, service.Resources?.BlockIO?.Weight);
            Assert.Equal(1024, service.Resources?.BlockIO?.DeviceReadBps.Single().Rate);
            Assert.Equal("app-spec", service.Resources?.CredentialSpec?.Config);
            Assert.Equal(["c 1:3 mr"], service.Resources?.DeviceCgroupRules);
            Assert.Equal(2, service.Resources?.CpuCount);
            Assert.Equal("10G", service.Resources?.StorageOptions["size"]);
            Assert.Contains("credential_spec", ComposeConfigRenderer.Render(project), StringComparison.Ordinal);
        }

        [Fact]
        public void Local_deploy_retains_swarm_fields_and_honors_replicas()
        {
            var project = Project("""
                services:
                  app:
                    image: alpine
                    deploy:
                      replicas: 2
                      resources: { limits: { memory: 64m } }
                      endpoint_mode: dnsrr
                      placement:
                        constraints: [node.role == worker]
                      update_config: { parallelism: 1 }
                """);

            Assert.Equal(2, project.Services["app"].Replicas);
            var deploy = project.Services["app"].Deploy;
            Assert.NotNull(deploy);
            Assert.Equal("dnsrr", deploy.EndpointMode);
            Assert.Contains("resources", deploy.Preserved.Keys);
            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3024");
            Assert.Equal(2, ComposePlanner.Create(project).Operations.Count(operation =>
                operation.Kind == ComposePlanOperationKind.CreateContainer));
        }

        [Fact]
        public void Composition_fields_are_preserved_and_diagnosed_for_local_apply()
        {
            var project = Project("""
                models:
                  assistant:
                    model: example
                services:
                  app:
                    image: alpine
                    provider:
                      type: model
                      options: { endpoint: local }
                    models: [assistant]
                    extends:
                      service: base
                    links: [db]
                  base:
                    environment: { BASE: inherited }
                  db:
                    image: alpine
                """);

            var app = project.Services["app"];
            Assert.Equal("model", app.Composition?.Provider);
            Assert.Equal(["assistant"], app.Composition?.Models);
            Assert.Null(app.Composition?.ExtendSource);
            Assert.Equal("inherited", app.Environment["BASE"]);
            Assert.Equal(["db"], app.Composition?.Links);
            Assert.Contains("assistant", project.Models.Keys);
            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3024");
            Assert.Throws<DockerConfigurationException>(() => ComposePlanner.Create(
                project,
                new ComposePlanOptions { Policy = new ComposePlanPolicy() }));
            var allowed = ComposePlanner.Create(
                project,
                new ComposePlanOptions { Policy = new ComposePlanPolicy { AllowCompositionFields = true } });
            var operation = allowed.Operations.Single(IsAppContainerOperation);
            Assert.Contains("compositionUnsupported", operation.Intent.Keys);
        }

        [Fact]
        public void Network_and_volume_driver_settings_survive_planning()
        {
            var project = Project("""
                services:
                  app:
                    image: alpine
                    networks: [front]
                    volumes: [data:/data]
                networks:
                  front:
                    driver: bridge
                    driver_opts: { com.example.network: "1" }
                    attachable: true
                    internal: true
                    ipam:
                      driver: default
                      config:
                        - subnet: 192.0.2.0/24
                          gateway: 192.0.2.1
                volumes:
                  data:
                    driver: local
                    driver_opts: { type: tmpfs }
                """);

            var network = project.Networks["front"];
            var volume = project.Volumes["data"];
            Assert.Equal("bridge", network.Driver);
            Assert.Equal("1", network.DriverOptions["com.example.network"]);
            Assert.True(network.Attachable);
            Assert.Equal("192.0.2.0/24", network.Ipam?.Pools.Single().Subnet);
            Assert.Equal("local", volume.Driver);
            Assert.Equal("tmpfs", volume.DriverOptions["type"]);
            var plan = ComposePlanner.Create(project);
            var networkOperation = plan.Operations.Single(IsNetworkOperation);
            var volumeOperation = plan.Operations.Single(IsVolumeOperation);
            Assert.Contains("driver", networkOperation.Intent.Keys);
            Assert.Contains("driverOptions", volumeOperation.Intent.Keys);
        }

        [Fact]
        public void Hooks_parse_and_pre_start_is_explicitly_deferred()
        {
            var project = Project("""
                services:
                  app:
                    image: alpine
                    pre_start:
                      - command: [echo, before]
                    post_start:
                      - command: [echo, after]
                        working_dir: /work
                    pre_stop:
                      - command: [echo, stop]
                """);

            var service = project.Services["app"];
            Assert.Single(service.Lifecycle.PreStart);
            Assert.Equal(["echo", "after"], service.Lifecycle.PostStart.Single().Command);
            Assert.Equal("/work", service.Lifecycle.PostStart.Single().WorkingDirectory);
            Assert.Single(service.Lifecycle.PreStop);
            Assert.Contains(project.Diagnostics, diagnostic => diagnostic.Code == "CP3024"
                && diagnostic.Path.EndsWith("pre_start", StringComparison.Ordinal));
        }

        private static bool IsAppContainerOperation(ComposePlanOperation operation)
            => operation.Kind == ComposePlanOperationKind.CreateContainer
                && operation.Labels["com.docker.compose.service"] == "app";

        private static bool IsNetworkOperation(ComposePlanOperation operation)
            => operation.Kind == ComposePlanOperationKind.CreateNetwork;

        private static bool IsVolumeOperation(ComposePlanOperation operation)
            => operation.Kind == ComposePlanOperationKind.CreateVolume;

        private static ComposeProject Project(string yaml)
        {
            var options = new ComposeResolveOptions { ProjectName = "demo" };
            return ComposeProject.Resolve(ComposeResolver.Resolve([ComposeDocument.Parse(yaml)], options), options);
        }
    }
}
