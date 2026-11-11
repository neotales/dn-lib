namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeStackDocumentTests
    {
        [Fact]
        public void Classify_treats_version_3_and_deploy_as_swarm_stack()
        {
            var document = Parse("""
                version: "3.8"
                services:
                  web:
                    image: example/web
                    deploy:
                      replicas: 2
                """);

            Assert.Equal(ComposeDocumentKind.SwarmStack, ComposeStackDocument.Classify(document));
        }

        [Fact]
        public void Classify_treats_version_3_without_deploy_as_swarm_stack()
        {
            var document = Parse("""
                version: "3.9"
                services:
                  web:
                    image: example/web
                """);

            Assert.Equal(ComposeDocumentKind.SwarmStack, ComposeStackDocument.Classify(document));
        }

        [Fact]
        public void Classify_treats_spec_watch_or_missing_v3_as_local()
        {
            var watch = Parse("""
                services:
                  web:
                    image: example/web
                    develop:
                      watch:
                        - path: ./src
                          action: rebuild
                """);
            var include = Parse("""
                include:
                  - extra.yaml
                services:
                  web:
                    image: example/web
                """);
            var plain = Parse("""
                services:
                  web:
                    image: example/web
                """);
            var version2 = Parse("""
                version: "2.4"
                services:
                  web:
                    image: example/web
                """);

            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(watch));
            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(include));
            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(plain));
            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(version2));
        }

        [Fact]
        public void Classify_marks_stack_deploy_plus_spec_features_as_mixed()
        {
            var watchAndDeploy = Parse("""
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
                """);
            var includeAndDeploy = Parse("""
                include:
                  - extra.yaml
                services:
                  web:
                    image: example/web
                    deploy:
                      replicas: 1
                """);

            Assert.Equal(ComposeDocumentKind.Mixed, ComposeStackDocument.Classify(watchAndDeploy));
            Assert.Equal(ComposeDocumentKind.Mixed, ComposeStackDocument.Classify(includeAndDeploy));
        }

        [Fact]
        public void Classify_uses_parsed_project_deploy_and_watch()
        {
            var stack = Project(
                """
                version: "3.8"
                services:
                  web:
                    image: example/web
                    deploy:
                      replicas: 2
                """,
                swarmDeploy: true);
            var local = Project(
                """
                services:
                  web:
                    image: example/web
                    develop:
                      watch:
                        - path: ./src
                          action: rebuild
                """);
            var mixed = Project(
                """
                services:
                  web:
                    image: example/web
                    deploy:
                      replicas: 2
                    develop:
                      watch:
                        - path: ./src
                          action: rebuild
                """,
                swarmDeploy: true);

            Assert.Equal(ComposeDocumentKind.SwarmStack, ComposeStackDocument.Classify(stack));
            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(local));
            Assert.Equal(ComposeDocumentKind.Mixed, ComposeStackDocument.Classify(mixed));
        }

        [Fact]
        public void Classify_treats_invalid_documents_as_local_specification()
        {
            var invalid = ComposeDocument.Parse("- app\n", "compose.yaml");

            Assert.Equal(ComposeDocumentKind.LocalSpecification, ComposeStackDocument.Classify(invalid));
        }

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
    }
}
