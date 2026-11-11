using System.Text.Json;

namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeBridgeTests
    {
        [Fact]
        public void Convert_maps_service_port_env_volume_and_network()
        {
            var document = ComposeDocument.Parse(
                """
                services:
                  web:
                    image: nginx:alpine
                    environment:
                      FOO: bar
                    ports:
                      - "8080:80"
                      - "81"
                    volumes:
                      - data:/var/lib/data
                      - ./src:/src
                    networks:
                      - front
                    deploy:
                      replicas: 2
                volumes:
                  data: {}
                networks:
                  front: {}
                """);

            var bridge = ComposeBridge.Convert(document);
            var service = Assert.Single(bridge.Services);
            var port = Assert.Single(service.Ports);

            Assert.Equal(ComposeBridgeDocument.CurrentApiVersion, bridge.ApiVersion);
            Assert.Equal(ComposeBridgeDocument.CurrentKind, bridge.Kind);
            Assert.Equal("web", service.Name);
            Assert.Equal("nginx:alpine", service.Image);
            Assert.Equal(2, service.Replicas);
            Assert.Equal("bar", service.Environment["FOO"]);
            Assert.Equal(8080, port.Published);
            Assert.Equal(80, port.Target);
            Assert.Equal("tcp", port.Protocol);
            Assert.Equal("data", Assert.Single(service.Volumes));
            Assert.Equal("front", Assert.Single(bridge.Networks).Name);
            Assert.Equal("data", Assert.Single(bridge.Volumes).Name);

            using var json = JsonDocument.Parse(bridge.ToJson());
            Assert.Equal(
                "neotales.compose/v1",
                json.RootElement.GetProperty("apiVersion").GetString());
            Assert.Equal(
                "ComposeBridge",
                json.RootElement.GetProperty("kind").GetString());
            Assert.Contains("\n  \"apiVersion\"", bridge.ToJson(), StringComparison.Ordinal);

            var yaml = bridge.ToYaml();
            Assert.Contains("apiVersion: neotales.compose/v1", yaml, StringComparison.Ordinal);
            Assert.Contains("kind: ComposeBridge", yaml, StringComparison.Ordinal);
            Assert.Contains("replicas: 2", yaml, StringComparison.Ordinal);
        }

        [Fact]
        public void Convert_defaults_replicas_to_one()
        {
            var document = ComposeDocument.Parse(
                """
                services:
                  web:
                    image: nginx:alpine
                """);

            var service = Assert.Single(ComposeBridge.Convert(document).Services);

            Assert.Equal(1, service.Replicas);
        }

        [Fact]
        public void Convert_ignores_unknown_service_fields_the_loader_drops()
        {
            var document = ComposeDocument.Parse(
                """
                services:
                  web:
                    image: nginx:alpine
                    custom_hint: ignored
                """);

            var service = Assert.Single(ComposeBridge.Convert(document).Services);

            Assert.Equal("nginx:alpine", service.Image);
        }

        [Fact]
        public void Convert_keeps_anchored_extension_fragments()
        {
            var document = ComposeDocument.Parse(
                """
                x-common: &common
                  image: nginx:alpine
                services:
                  web:
                    image: nginx:alpine
                """);

            var service = Assert.Single(ComposeBridge.Convert(document).Services);

            Assert.Equal("web", service.Name);
        }

        [Fact]
        public void Convert_rejects_bake_extensions()
        {
            var document = ComposeDocument.Parse(
                """
                services:
                  web:
                    image: nginx:alpine
                    build:
                      context: .
                      x-bake:
                        platforms:
                          - linux/amd64
                """);

            var error = Assert.Throws<DockerConfigurationException>(
                () => ComposeBridge.Convert(document));

            Assert.Contains("x-bake", error.Message, StringComparison.Ordinal);
            Assert.Contains("build behavior", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Convert_rejects_unknown_extensions()
        {
            var document = ComposeDocument.Parse(
                """
                x-custom:
                  note: keep
                services:
                  web:
                    image: nginx:alpine
                """);

            var error = Assert.Throws<DockerConfigurationException>(
                () => ComposeBridge.Convert(document));

            Assert.Contains("x-custom", error.Message, StringComparison.Ordinal);
            Assert.Contains("not converted", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Convert_rejects_bake_only_files()
        {
            var document = ComposeDocument.Parse(
                """
                target:
                  app:
                    dockerfile: Dockerfile
                """);

            var error = Assert.Throws<DockerConfigurationException>(
                () => ComposeBridge.Convert(document));

            Assert.Contains("Bake-only", error.Message, StringComparison.Ordinal);
        }
    }
}
