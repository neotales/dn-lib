using Neotales.Docker.Cli.Compose;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class SprigComposeTests
    {
        [Fact]
        public void Source_without_actions_is_unchanged()
        {
            const string source = "image: ${IMAGE}\n";

            string rendered = SprigCompose.Render(
                source,
                "compose.yaml",
                new Dictionary<string, string?>(),
                "demo");

            Assert.Equal(source, rendered);
        }

        [Fact]
        public void Project_renders_the_project_name()
        {
            string rendered = SprigCompose.Render(
                "{{ .Project }}",
                "compose.yaml",
                new Dictionary<string, string?>(),
                "demo");

            Assert.Equal("demo", rendered);
        }

        [Fact]
        public void Env_uses_the_value_and_default_when_missing()
        {
            const string indexed =
                """{{ index .Env "IMAGE_TAG" | default "latest" }}""";
            const string field =
                """{{ .Env.IMAGE_TAG | default "latest" }}""";
            Dictionary<string, string?> presentEnv = new()
            {
                ["IMAGE_TAG"] = "1.2.3",
            };
            Dictionary<string, string?> missingEnv = [];

            string indexedPresent = SprigCompose.Render(
                indexed,
                "compose.yaml",
                presentEnv,
                "demo");
            string fieldPresent = SprigCompose.Render(
                field,
                "compose.yaml",
                presentEnv,
                "demo");
            string fieldMissing = SprigCompose.Render(
                field,
                "compose.yaml",
                missingEnv,
                "demo");

            Assert.Equal("1.2.3", indexedPresent);
            Assert.Equal("1.2.3", fieldPresent);
            Assert.Equal("latest", fieldMissing);
        }
    }
}
