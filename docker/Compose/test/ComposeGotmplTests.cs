namespace Neotales.Docker.Compose.Tests
{

    [Trait(ComposeTestTraits.Kind, ComposeTestTraits.Unit)]
    public sealed class ComposeGotmplTests
    {
        [Fact]
        public void Gotmpl_uses_values_and_dotenv_and_expands_after_render()
        {
            string directory = CreateDirectory();
            try
            {
                string template = """
                    services:
                      app:
                        image: nginx:{{ .values.image }}
                        environment:
                          FROM_TEMPLATE: {{ .env.SOURCE }}
                          FROM_ENV: $SOURCE
                    """;
                File.WriteAllText(
                    Path.Combine(directory, "compose.gotmpl"),
                    template);
                File.WriteAllText(
                    Path.Combine(directory, "values.yaml"),
                    "image: nginx:1.2.3\n");
                File.WriteAllText(
                    Path.Combine(directory, ".env"),
                    "SOURCE=dotenv\n");

                ComposeAppBuilder builder = new ComposeAppBuilder()
                    .WithProjectDirectory(directory)
                    .AddFile("compose.gotmpl");

                string yaml = builder.BuildYaml();
                Assert.Contains("image: \"nginx:nginx:1.2.3\"", yaml, StringComparison.Ordinal);
                Assert.Contains("FROM_TEMPLATE: \"dotenv\"", yaml, StringComparison.Ordinal);
                Assert.Contains("FROM_ENV: \"dotenv\"", yaml, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Values_are_ignored_without_a_gotmpl_compose_file()
        {
            string directory = CreateDirectory();
            try
            {
                File.WriteAllText(
                    Path.Combine(directory, "compose.yaml"),
                    "services:\n  app:\n    image: nginx\n");
                File.WriteAllText(
                    Path.Combine(directory, "values.yaml"),
                    "not: [valid\n");

                ComposeAppBuilder builder = new ComposeAppBuilder()
                    .WithProjectDirectory(directory)
                    .AddFile("compose.yaml");

                Assert.Contains("nginx", builder.BuildYaml(), StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Explicit_json_values_override_auto_values()
        {
            string directory = CreateDirectory();
            try
            {
                File.WriteAllText(
                    Path.Combine(directory, "compose.gotmpl"),
                    "image: {{ .values.image }}\n");
                File.WriteAllText(
                    Path.Combine(directory, "values.yaml"),
                    "image: old\n");
                string values = Path.Combine(directory, "override.json");
                File.WriteAllText(values, "{\"image\":\"new\"}\n");

                ComposeAppBuilder builder = new ComposeAppBuilder()
                    .WithProjectDirectory(directory)
                    .AddFile("compose.gotmpl")
                    .AddValuesFile(values);

                Assert.Equal("image: \"new\"\n", builder.BuildYaml());
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private static string CreateDirectory()
        {
            string directory = Path.Combine(
                Path.GetTempPath(),
                "compose-gotmpl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }
    }
}
