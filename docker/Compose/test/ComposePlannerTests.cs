namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposePlannerTests
    {
        [Fact]
        public void Create_includes_normalized_develop_watch_rules_in_the_configuration_digest()
        {
            var sync = Project("""
                services:
                  app:
                    image: alpine
                    develop:
                      watch: [{ path: ./src, target: /app, action: sync }]
                """);
            var restart = Project("""
                services:
                  app:
                    image: alpine
                    develop:
                      watch: [{ path: ./src, target: /app, action: sync+restart }]
                """);

            var first = ComposePlanner.Create(sync);
            var second = ComposePlanner.Create(restart);

            Assert.NotEqual(first.ConfigurationDigest, second.ConfigurationDigest);
            Assert.Contains("sync\\u002Brestart", second.ConfigJson, StringComparison.Ordinal);
        }

        [Fact]
        public void Create_omits_pull_for_never_and_build_policies()
        {
            var never = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    pull_policy: never
                """);
            var build = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    pull_policy: build
                    build: .
                """);
            var missing = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    pull_policy: missing
                """);

            Assert.DoesNotContain(
                ComposePlanner.Create(never).Operations,
                operation => operation.Kind == ComposePlanOperationKind.PullImage);
            Assert.DoesNotContain(
                ComposePlanner.Create(build).Operations,
                operation => operation.Kind == ComposePlanOperationKind.PullImage);
            Assert.Contains(
                ComposePlanner.Create(missing).Operations,
                operation => operation.Kind == ComposePlanOperationKind.PullImage
                    && operation.Intent["pull_policy"] == "missing");
        }

        [Fact]
        public void Create_is_daemon_free_stable_redacted_and_marks_lifecycle_operations()
        {
            var project = Project("""
                name: demo
                services:
                  database:
                    image: postgres:latest
                    environment:
                      POSTGRES_PASSWORD: super-secret
                  api:
                    image: example/api
                    depends_on: [database]
                    ports: ["8080:80"]
                    volumes: [data:/data]
                networks:
                  private: {}
                  outside:
                    external: true
                volumes:
                  data: {}
                """);

            var first = ComposePlanner.Create(project, new ComposePlanOptions { IncludeDownOperations = true });
            var second = ComposePlanner.Create(project, new ComposePlanOptions { IncludeDownOperations = true });

            Assert.Equal(first.ConfigurationDigest, second.ConfigurationDigest);
            Assert.Equal(first.ConfigJson, second.ConfigJson);
            Assert.Equal(first.Operations.Select(operation => operation.Id), second.Operations.Select(operation => operation.Id));
            Assert.DoesNotContain("super-secret", first.ConfigJson, StringComparison.Ordinal);
            Assert.Contains("redacted", first.ConfigJson, StringComparison.Ordinal);
            Assert.Equal("demo_data", first.Operations.Single(operation => operation.Kind == ComposePlanOperationKind.CreateVolume).ResourceName);
            Assert.Equal("demo-api-1", first.Operations.Single(operation => operation.Kind == ComposePlanOperationKind.CreateContainer && operation.ResourceName.Contains("api", StringComparison.Ordinal)).ResourceName);
            Assert.DoesNotContain(first.Operations, operation => operation.ResourceName == "demo_outside");
            Assert.All(first.Operations.Where(operation => operation.IsDestructive), operation => Assert.Contains(operation.Kind, new[] { ComposePlanOperationKind.RemoveContainer, ComposePlanOperationKind.RemoveNetwork, ComposePlanOperationKind.RemoveVolume }));
        }

        [Fact]
        public void Create_applies_policy_before_a_plan_can_be_used()
        {
            var project = Project("""
                name: demo
                services:
                  app:
                    image: alpine
                    privileged: true
                    devices: [/dev/null:/dev/null]
                    build: .
                    ports: ["8080:80"]
                    volumes: [./host:/work, /var/run/docker.sock:/var/run/docker.sock]
                """);

            var error = Assert.Throws<DockerConfigurationException>(() => ComposePlanner.Create(project, new ComposePlanOptions { Policy = new ComposePlanPolicy { AllowImagePulls = false } }));
            Assert.Contains("CP4001", error.Message, StringComparison.Ordinal);

            error = Assert.Throws<DockerConfigurationException>(() => ComposePlanner.Create(project, new ComposePlanOptions { PullImages = false, Policy = new ComposePlanPolicy() }));
            Assert.Contains("CP4001", error.Message, StringComparison.Ordinal);

            var plan = ComposePlanner.Create(project, new ComposePlanOptions { PullImages = false, Policy = new ComposePlanPolicy { AllowHostPaths = true, AllowPrivilegedServices = true, AllowDevices = true, AllowBuildContexts = true, AllowDockerSocketMounts = true, AllowPublishedPorts = true } });
            Assert.All(["hostPath", "privileged", "device", "buildContext", "dockerSocket", "publishedPort"], key => Assert.True(plan.Operations.Single(operation => operation.Kind == ComposePlanOperationKind.CreateContainer).Intent.ContainsKey(key)));
        }

        [Fact]
        public void Create_rejects_invalid_projects()
        {
            var project = Project("""
                services:
                  app:
                    image: alpine
                    depends_on: [missing]
                """);

            Assert.Throws<DockerConfigurationException>(() => ComposePlanner.Create(project));
        }

        [Fact]
        public void Create_uses_deterministic_names_for_each_replica()
        {
            var project = Project("""
                name: demo
                services:
                  worker:
                    image: alpine
                    scale: 3
                """);

            var plan = ComposePlanner.Create(project);

            Assert.Equal(["demo-worker-1", "demo-worker-2", "demo-worker-3"], plan.Operations.Where(operation => operation.Kind == ComposePlanOperationKind.CreateContainer).Select(operation => operation.ResourceName));
        }

        [Fact]
        public void Create_ignores_version_and_omits_unselected_profiles()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "spec", "compose.yaml");
            var yaml = File.ReadAllText(file);
            var defaultProject = Project(yaml, file);
            var batchProject = Project(
                yaml,
                file,
                new ComposeResolveOptions
                {
                    Profiles = new HashSet<string>(["batch"], StringComparer.Ordinal),
                });

            var withoutProfile = ComposePlanner.Create(defaultProject, new ComposePlanOptions { PullImages = false });
            var withProfile = ComposePlanner.Create(batchProject, new ComposePlanOptions { PullImages = false });

            Assert.Equal("specfixture", withoutProfile.ProjectName);
            Assert.Equal(
                [
                    "specfixture-web-1", "specfixture-web-2", "specfixture-web-3",
                    "specfixture-web-4", "specfixture-web-5", "specfixture-web-6",
                    "specfixture-web-7", "specfixture-web-8", "specfixture-web-9",
                ],
                withoutProfile.Operations
                    .Where(operation =>
                        operation.Kind == ComposePlanOperationKind.CreateContainer)
                    .Select(operation => operation.ResourceName));
            Assert.Equal(
                [
                    "specfixture-web-1", "specfixture-web-2", "specfixture-web-3",
                    "specfixture-web-4", "specfixture-web-5", "specfixture-web-6",
                    "specfixture-web-7", "specfixture-web-8", "specfixture-web-9",
                    "specfixture-worker-1",
                ],
                withProfile.Operations
                    .Where(operation =>
                        operation.Kind == ComposePlanOperationKind.CreateContainer)
                    .Select(operation => operation.ResourceName));
        }

        [Fact]
        public void Create_keeps_unsupported_attributes_as_diagnostics()
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "spec", "compose.yaml");
            var project = Project(File.ReadAllText(file), file);
            var plan = ComposePlanner.Create(project, new ComposePlanOptions { PullImages = false });
            var container = plan.Operations.First(
                operation => operation.Kind == ComposePlanOperationKind.CreateContainer);

            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Path == "$.include");
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Path == "$.services.web.ipc");
            Assert.DoesNotContain(
                project.Diagnostics,
                diagnostic => diagnostic.Code == "CP3024"
                    && diagnostic.Path == "$.services.web.deploy");
            Assert.DoesNotContain(project.Diagnostics, diagnostic => diagnostic.Path == "$.version");
            Assert.Equal(9, project.Services["web"].Replicas);
            Assert.NotNull(project.Services["web"].Deploy);
            Assert.Equal("host", project.Services["web"].Ipc);
            Assert.Contains("\"ipc\": \"host\"", plan.ConfigJson, StringComparison.Ordinal);
            Assert.DoesNotContain("extra.yaml", plan.ConfigJson, StringComparison.Ordinal);
            Assert.True(container.Intent.ContainsKey("privileged"));
            Assert.Equal("specfixture-web-1", container.ResourceName);
            Assert.Equal(9, plan.Operations.Count(operation =>
                operation.Kind == ComposePlanOperationKind.CreateContainer
                && operation.ResourceName.StartsWith("specfixture-web-", StringComparison.Ordinal)));
        }

        private static ComposeProject Project(string yaml, string filePath = "compose.yaml", ComposeResolveOptions? options = null)
        {
            var resolved = ComposeResolver.Resolve([ComposeDocument.Parse(yaml, filePath)], options);
            return ComposeProject.Resolve(resolved, options);
        }
    }
}
