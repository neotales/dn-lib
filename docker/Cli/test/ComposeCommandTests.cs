using System.CommandLine;

using Neotales.Docker.Cli;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ComposeCommandTests
    {
        [Fact]
        public void Create_exposes_compose_and_its_subcommands()
        {
            Command command = ComposeCommand.Create();
            string[] names = command.Subcommands
                .Select(static item => item.Name)
                .ToArray();

            Assert.Equal("compose", command.Name);
            Assert.Contains("config", names);
            Assert.Contains("merge", names);
            Assert.Contains("up", names);
            Assert.Contains("down", names);
            Assert.Contains("ps", names);
            Assert.Contains("logs", names);
            Assert.Contains("pull", names);
            Assert.Contains("exec", names);
            Assert.Contains("run", names);

            RootCommand root = new("ndocker test");
            root.Subcommands.Add(command);
            ParseResult interactive = root.Parse(["compose", "exec", "-it", "web", "sh"]);
            string tokens = string.Join(
                ",",
                interactive.Tokens.Select(token => $"{token.Type}:{token.Value}"));
            Assert.Empty(interactive.Errors);
            Assert.Contains("Option:-i", tokens, StringComparison.Ordinal);
            Assert.Contains("Option:-t", tokens, StringComparison.Ordinal);
            Assert.Contains("Argument:web", tokens, StringComparison.Ordinal);
            Assert.Contains("Argument:sh", tokens, StringComparison.Ordinal);
        }

        [Fact]
        public void Config_prints_the_service_name()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-compose-").FullName;
            try
            {
                string yaml = """
                    services:
                      web:
                        image: nginx:alpine
                    """;
                File.WriteAllText(Path.Combine(directory, "compose.yaml"), yaml);
                (int code, string output, string error) = Invoke(
                [
                    "compose",
                    "--project-directory",
                    directory,
                    "--project-name",
                    "ndocker-test",
                    "config",
                ]);

                Assert.True(code == 0, $"exit {code}: {error}");
                Assert.Contains("web", output, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Config_sprig_renders_the_project_name()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-compose-").FullName;
            try
            {
                string yaml = """
                    services:
                      web:
                        image: nginx:{{ .Project | default "app" }}
                    """;
                File.WriteAllText(Path.Combine(directory, "compose.yaml"), yaml);
                (int code, string output, string error) = Invoke(
                [
                    "compose",
                    "--project-directory",
                    directory,
                    "--project-name",
                    "demo",
                    "--sprig",
                    "config",
                ]);

                Assert.Equal(0, code);
                Assert.Contains("nginx:demo", output, StringComparison.Ordinal);
                Assert.DoesNotContain("   at ", error, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Merge_writes_gotmpl_output_to_a_file()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-compose-").FullName;
            try
            {
                File.WriteAllText(
                    Path.Combine(directory, "compose.gotmpl"),
                    "services:\n  web:\n    image: nginx:{{ .values.tag }}\n");
                File.WriteAllText(
                    Path.Combine(directory, "values.yaml"),
                    "tag: stable\n");
                string outputPath = Path.Combine(directory, "merged.yaml");
                (int code, string output, string error) = Invoke(
                [
                    "compose",
                    "--project-directory",
                    directory,
                    "merge",
                    "--output",
                    outputPath,
                ]);

                Assert.True(code == 0, $"exit {code}: {error}");
                Assert.Empty(output);
                Assert.Contains("nginx:stable", File.ReadAllText(outputPath), StringComparison.Ordinal);
                Assert.DoesNotContain("   at ", error, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Merge_rejects_commands_outside_the_allow_list()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-compose-").FullName;
            try
            {
                File.WriteAllText(
                    Path.Combine(directory, "compose.yaml"),
                    "services:\n  web:\n    image: $(not-allowed)\n");
                File.WriteAllText(
                    Path.Combine(directory, "ndocker.json"),
                    "{\"commandSubstitution\":true,\"allowedCommands\":[\"printf\"]}\n");
                (int code, _, string error) = Invoke(
                [
                    "compose",
                    "--project-directory",
                    directory,
                    "merge",
                ]);

                Assert.NotEqual(0, code);
                Assert.Contains("rejected", error, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Config_rejects_an_unclosed_template()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-compose-").FullName;
            try
            {
                string yaml = """
                    services:
                      web:
                        image: nginx:{{ .Project
                    """;
                File.WriteAllText(Path.Combine(directory, "compose.yaml"), yaml);
                (int code, _, string error) = Invoke(
                [
                    "compose",
                    "--project-directory",
                    directory,
                    "--sprig",
                    "config",
                ]);

                Assert.NotEqual(0, code);
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.DoesNotContain("   at ", error, StringComparison.Ordinal);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private static (int code, string output, string error) Invoke(string[] args)
        {
            RootCommand root = new("ndocker test");
            root.Subcommands.Add(ComposeCommand.Create());
            ParseResult parsed = root.Parse(args);
            StringWriter output = new();
            StringWriter error = new();
            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = output,
                Error = error,
            });
            return (code, output.ToString(), error.ToString());
        }
    }
}
