namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeStackPlannerTests
    {
        [Fact]
        public void Create_requires_explicit_opt_in()
        {
            var document = Parse(SwarmYaml);
            var project = Project(SwarmYaml, swarmDeploy: true);
            var capabilities = ManagerCapabilities();
            var disabled = new ComposeSwarmExecutionOptions();

            var documentError = Assert.Throws<DockerConfigurationException>(
                () => ComposeStackPlanner.Create(document, project, capabilities, disabled));
            var projectError = Assert.Throws<DockerConfigurationException>(
                () => ComposeStackPlanner.Create(project, capabilities, disabled));

            Assert.Contains("opt-in", documentError.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("opt-in", projectError.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Create_rejects_local_specification()
        {
            var yaml = """
                services:
                  web:
                    image: example/web
                """;
            var document = Parse(yaml);
            var project = Project(yaml);

            AssertRejectedKind(document, project, ComposeDocumentKind.LocalSpecification);
        }

        [Fact]
        public void Create_rejects_mixed_documents()
        {
            var yaml = """
                version: "3.8"
                services:
                  web:
                    image: example/web
                    deploy:
                      replicas: 2
                    develop:
                      watch:
                        - path: ./src
                          action: rebuild
                """;
            var document = Parse(yaml);
            var project = Project(yaml, swarmDeploy: true);

            AssertRejectedKind(document, project, ComposeDocumentKind.Mixed);
        }

        [Fact]
        public void Create_plans_swarm_stack_through_swarm_planner()
        {
            var document = Parse(SwarmYaml);
            var project = Project(SwarmYaml, swarmDeploy: true);
            var capabilities = ManagerCapabilities();
            var options = new ComposeSwarmExecutionOptions
            {
                Enabled = true,
            };

            var fromDocument = ComposeStackPlanner.Create(document, project, capabilities, options);
            var fromProject = ComposeStackPlanner.Create(project, capabilities, options);
            var expected = ComposeSwarmPlanner.Create(project, capabilities, options);

            AssertSamePlan(expected, fromDocument);
            AssertSamePlan(expected, fromProject);
            Assert.Equal("demo_web", Assert.Single(fromProject.Services).Parameters.Name);
            var mode = fromProject.Services[0].Parameters.Labels!["com.neotales.compose.execution-mode"];
            Assert.Equal("swarm", mode);
        }

        [Fact]
        public void Create_uses_document_classification_for_version_3()
        {
            var yaml = """
                version: "3.8"
                name: demo
                services:
                  web:
                    image: example/web
                """;
            var document = Parse(yaml);
            var project = Project(yaml);
            var capabilities = ManagerCapabilities();
            var options = new ComposeSwarmExecutionOptions
            {
                Enabled = true,
            };

            Assert.Equal(ComposeDocumentKind.SwarmStack, ComposeStackDocument.Classify(document));
            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(project));

            var plan = ComposeStackPlanner.Create(document, project, capabilities, options);
            var projectError = Assert.Throws<DockerConfigurationException>(
                () => ComposeStackPlanner.Create(project, capabilities, options));

            Assert.Equal("demo_web", Assert.Single(plan.Services).Parameters.Name);
            Assert.Contains(
                nameof(ComposeDocumentKind.LocalSpecification),
                projectError.Message,
                StringComparison.Ordinal);
        }

        private static void AssertSamePlan(ComposeSwarmPlan expected, ComposeSwarmPlan actual)
        {
            Assert.Equal(expected.ProjectName, actual.ProjectName);
            Assert.Equal(expected.ConfigurationDigest, actual.ConfigurationDigest);
            Assert.Equal(expected.Services.Count, actual.Services.Count);
            for (var index = 0; index < expected.Services.Count; index++)
            {
                Assert.Equal(expected.Services[index].Service, actual.Services[index].Service);
                Assert.Equal(expected.Services[index].Parameters.Name, actual.Services[index].Parameters.Name);
            }
        }

        private static void AssertRejectedKind(ComposeDocument document, ComposeProject project, ComposeDocumentKind kind)
        {
            var capabilities = ManagerCapabilities();
            var options = new ComposeSwarmExecutionOptions
            {
                Enabled = true,
            };

            var documentError = Assert.Throws<DockerConfigurationException>(
                () => ComposeStackPlanner.Create(document, project, capabilities, options));
            var projectError = Assert.Throws<DockerConfigurationException>(
                () => ComposeStackPlanner.Create(project, capabilities, options));

            Assert.Equal(kind, ComposeStackDocument.Classify(document));
            Assert.Equal(kind, ComposeStackDocument.Classify(project));
            Assert.Contains(kind.ToString(), documentError.Message, StringComparison.Ordinal);
            Assert.Contains(kind.ToString(), projectError.Message, StringComparison.Ordinal);
        }

        private const string SwarmYaml = """
            version: "3.8"
            name: demo
            services:
              web:
                image: example/web
                deploy:
                  replicas: 2
            """;

        private static ComposeDocument Parse(string yaml)
        {
            return ComposeDocument.Parse(yaml, "compose.yaml");
        }

        private static ComposeProject Project(string yaml, bool swarmDeploy = false)
        {
            var options = new ComposeResolveOptions
            {
                EnableSwarmDeploy = swarmDeploy,
            };
            return ComposeProject.Resolve(ComposeResolver.Resolve([Parse(yaml)], options), options);
        }

        private static ComposeDockerCapabilities ManagerCapabilities()
        {
            return new ComposeDockerCapabilities(new Version(1, 56), new Version(1, 24), "29.0.0", true, "swarm-id", true, "active");
        }
    }
}
