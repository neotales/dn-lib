using System.CommandLine;

using Neotales.Docker.Cli;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ComposeBridgeCommandTests
    {
        [Fact]
        public void Create_exposes_bridge_convert_and_help_parses()
        {
            Command command = ComposeBridgeCommand.Create();
            Command convert = Assert.Single(command.Subcommands);

            Assert.Equal("bridge", command.Name);
            Assert.Equal("convert", convert.Name);

            (int code, string output, string error) = Invoke(
                ["bridge", "convert", "--help"]);

            Assert.Equal(0, code);
            Assert.Contains("convert", output, StringComparison.Ordinal);
            Assert.Contains("--file", output, StringComparison.Ordinal);
            Assert.Contains("--format", output, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", error, StringComparison.Ordinal);
        }

        [Fact]
        public void Convert_prints_indented_json_without_a_daemon()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-bridge-").FullName;
            try
            {
                string compose = """
                    services:
                      web:
                        image: nginx:alpine
                        environment:
                          FOO: bar
                        ports:
                          - "8080:80"
                        volumes:
                          - data:/var/lib/data
                    volumes:
                      data: {}
                    networks:
                      front: {}
                    """;
                File.WriteAllText(
                    Path.Combine(directory, "compose.yaml"),
                    compose);
                (int code, string output, string error) = Invoke(
                [
                    "bridge",
                    "convert",
                    "--project-directory",
                    directory,
                ]);

                Assert.Equal(0, code);
                Assert.Contains(
                    "\"apiVersion\": \"neotales.compose/v1\"",
                    output,
                    StringComparison.Ordinal);
                Assert.Contains("\"kind\": \"ComposeBridge\"", output, StringComparison.Ordinal);
                Assert.Contains("nginx:alpine", output, StringComparison.Ordinal);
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
            root.Subcommands.Add(ComposeBridgeCommand.Create());
            ParseResult parsed = root.Parse(args);
            Assert.Empty(parsed.Errors);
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
