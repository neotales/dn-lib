using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text;
using System.Text.Json;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ResourceCommandTests
    {
        [Theory]
        [InlineData("network")]
        [InlineData("volume")]
        [InlineData("system")]
        [InlineData("plugin")]
        public void Group_help_exits_zero(string group)
        {
            ParseResult parsed = CreateRoot().Parse([group, "--help"]);
            int code = InvokeQuiet(parsed);
            Assert.Equal(0, code);
        }

        [Theory]
        [InlineData("context ls")]
        [InlineData("context inspect remote")]
        [InlineData("context show")]
        public void Context_commands_parse(string commandLine)
        {
            string[] arguments = commandLine.Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries);
            ParseResult parsed = CreateRoot().Parse(arguments);

            Assert.Empty(parsed.Errors);
        }

        [Fact]
        public void Network_inspect_without_a_network_fails()
        {
            ParseResult parsed = CreateRoot().Parse(["network", "inspect"]);
            StringWriter output = new();
            StringWriter error = new();
            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = output,
                Error = error,
            });

            string visible = Shown(parsed, output.ToString(), error.ToString());
            Assert.NotEqual(0, code);
            Assert.False(string.IsNullOrWhiteSpace(visible));
        }

        [Fact]
        public void Group_flags_are_parsed_before_the_subcommand()
        {
            ParseResult parsed = CreateRoot().Parse(
                ["network", "--host", "http://localhost:2375", "ls"]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("ls", parsed.CommandResult.Command.Name);
            string tokens = string.Join(
                ",",
                parsed.Tokens.Select(token => $"{token.Type}:{token.Value}"));
            Assert.Contains("Option:--host", tokens, StringComparison.Ordinal);
        }

        [Fact]
        public void Plugin_list_prints_docker_columns()
        {
            PluginResponse enabled = JsonSerializer.Deserialize<PluginResponse>(
                """
                {
                  "Id": "sha256:0123456789abcdef0123",
                  "Name": "vieux/sshfs:latest",
                  "Enabled": true,
                  "Config": { "Description": "sshFS plugin for Docker" }
                }
                """)!;
            PluginResponse disabled = new()
            {
                Id = "abcdef0123456789abcd",
                Name = "empty:latest",
                Enabled = false,
            };
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            ResourceCommands.WritePlugins(console, [enabled, disabled]);

            string[] lines = Lines(output.ToString());
            Assert.Equal(3, lines.Length);
            AssertColumnOrder(
                lines[0],
                ["ID", "NAME", "DESCRIPTION", "ENABLED"]);
            Assert.Contains("0123456789ab", lines[1], StringComparison.Ordinal);
            Assert.Contains("vieux/sshfs:latest", lines[1], StringComparison.Ordinal);
            Assert.Contains("sshFS plugin for Docker", lines[1], StringComparison.Ordinal);
            Assert.EndsWith("true", lines[1]);
            Assert.DoesNotContain("sha256:", lines[1], StringComparison.Ordinal);
            Assert.Contains("abcdef012345", lines[2], StringComparison.Ordinal);
            Assert.EndsWith("false", lines[2]);
            Assert.True(Gap(lines[0], "ID", "NAME") >= 3);
        }

        [Fact]
        public void Context_list_marks_the_current_context()
        {
            DockerContext current = new(
                "desktop",
                new Uri("unix:///var/run/docker.sock"),
                "Docker Desktop",
                false,
                null);
            DockerContext other = new(
                "remote",
                new Uri("tcp://docker.example:2376"),
                null,
                true,
                "/certs");
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            ResourceCommands.WriteContexts(console, [current, other], "desktop");

            string[] lines = Lines(output.ToString());
            Assert.Equal(3, lines.Length);
            AssertColumnOrder(
                lines[0],
                ["NAME", "DESCRIPTION", "DOCKER ENDPOINT", "ERROR"]);
            Assert.Contains("desktop *", lines[1], StringComparison.Ordinal);
            Assert.Contains("Docker Desktop", lines[1], StringComparison.Ordinal);
            Assert.Contains(current.Endpoint.ToString(), lines[1], StringComparison.Ordinal);
            Assert.StartsWith("remote", lines[2]);
            Assert.DoesNotContain("*", lines[2], StringComparison.Ordinal);
            Assert.Contains(other.Endpoint.ToString(), lines[2], StringComparison.Ordinal);
            Assert.EndsWith("ERROR", lines[0]);
        }

        [Fact]
        public void Context_inspect_prints_one_indented_json_object()
        {
            DockerContext context = new(
                "remote",
                new Uri("tcp://docker.example:2376"),
                "test daemon",
                true,
                "/certs");
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            int code = ResourceCommands.WriteContextInspection(
                console,
                "remote",
                [context]);

            Assert.Equal(0, code);
            string text = output.ToString();
            Assert.StartsWith("[", text.TrimStart());
            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            Assert.Equal(JsonValueKind.Array, root.ValueKind);
            JsonElement item = Assert.Single(root.EnumerateArray());
            Assert.Equal("remote", item.GetProperty("Name").GetString());
            Assert.Equal(
                "test daemon",
                item.GetProperty("Metadata").GetProperty("Description").GetString());
            JsonElement endpoint = item.GetProperty("Endpoints").GetProperty("docker");
            Assert.Equal(context.Endpoint.ToString(), endpoint.GetProperty("Host").GetString());
            Assert.False(endpoint.GetProperty("SkipTLSVerify").GetBoolean());
            Assert.Equal(
                "/certs",
                item.GetProperty("Storage").GetProperty("TLSPath").GetString());
        }

        [Fact]
        public void Context_inspect_missing_name_writes_stderr_and_exits_one()
        {
            StringWriter output = new();
            StringWriter error = new();
            CliConsole console = new(output, error, interactive: false);

            int code = ResourceCommands.WriteContextInspection(
                console,
                "missing",
                []);

            Assert.Equal(1, code);
            Assert.Equal(string.Empty, output.ToString());
            Assert.Contains(
                "Docker context 'missing' was not found.",
                error.ToString(),
                StringComparison.Ordinal);
        }

        [Fact]
        public void Disk_usage_prints_the_docker_summary()
        {
            DockerDiskUsageResponse usage = new()
            {
                LayersSize = 15,
                Images =
                [
                    new ImagesListResponse { Containers = 1, Size = 10 },
                    new ImagesListResponse { Size = 5 },
                ],
                Containers =
                [
                    new ContainerListResponse { State = "running", SizeRw = 4 },
                    new ContainerListResponse { State = "exited", SizeRw = 4 },
                ],
                Volumes =
                [
                    JsonElement.Parse(
                        """{"UsageData":{"Size":10,"RefCount":1}}"""),
                    JsonElement.Parse(
                        """{"UsageData":{"Size":10,"RefCount":0}}"""),
                ],
                BuildCache =
                [
                    new BuildCacheRecord { Size = 7, InUse = true },
                    new BuildCacheRecord { Size = 3 },
                ],
            };
            StringWriter output = new();

            ResourceCommands.WriteDiskUsage(
                new CliConsole(output, new StringWriter(), interactive: false),
                usage);

            string text = output.ToString();
            Assert.Contains(
                "TYPE",
                text,
                StringComparison.Ordinal);
            Assert.Contains("Images", text, StringComparison.Ordinal);
            Assert.Contains("5B (33%)", text, StringComparison.Ordinal);
            Assert.Contains("Containers", text, StringComparison.Ordinal);
            Assert.Contains("4B (50%)", text, StringComparison.Ordinal);
            Assert.Contains("Local Volumes", text, StringComparison.Ordinal);
            Assert.Contains("Build Cache", text, StringComparison.Ordinal);
            Assert.Contains("3B (30%)", text, StringComparison.Ordinal);
        }

        private static RootCommand CreateRoot()
        {
            RootCommand root = new("ndocker resource test");
            ResourceCommands.AddTo(root);
            return root;
        }

        private static int InvokeQuiet(ParseResult parsed)
        {
            return parsed.Invoke(new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = new StringWriter(),
            });
        }

        private static string Shown(
            ParseResult parsed,
            string output,
            string error)
        {
            StringBuilder builder = new();
            builder.Append(output);
            builder.Append(error);
            foreach (ParseError item in parsed.Errors)
                builder.AppendLine(item.Message);

            return builder.ToString();
        }

        private static string[] Lines(string text)
        {
            return text.Split(
                Environment.NewLine,
                StringSplitOptions.RemoveEmptyEntries);
        }

        private static void AssertColumnOrder(string header, string[] names)
        {
            int previous = -1;
            foreach (string name in names)
            {
                int index = header.IndexOf(name, StringComparison.Ordinal);
                Assert.True(index > previous, header);
                previous = index;
            }
        }

        private static int Gap(string header, string left, string right)
        {
            int start = header.IndexOf(left, StringComparison.Ordinal) + left.Length;
            int end = header.IndexOf(right, StringComparison.Ordinal);
            return end - start;
        }
    }
}
