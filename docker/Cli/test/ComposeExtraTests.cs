using System.CommandLine;
using System.Text;

using Neotales.Docker.Cli;
using Neotales.Docker.Cli.Console;
using Neotales.Docker.Compose;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ComposeExtraTests
    {
        [Fact]
        public void Create_exposes_local_compose_operations_without_build_or_bridge()
        {
            Command compose = ComposeCommand.Create();
            string[] actual = compose.Subcommands
                .Select(static command => command.Name)
                .Order(StringComparer.Ordinal)
                .ToArray();
            string[] expected =
            [
                "attach",
                "commit",
                "config",
                "cp",
                "create",
                "down",
                "events",
                "exec",
                "export",
                "images",
                "kill",
                "logs",
                "ls",
                "merge",
                "pause",
                "port",
                "ps",
                "publish",
                "pull",
                "push",
                "restart",
                "rm",
                "run",
                "scale",
                "start",
                "stats",
                "stop",
                "top",
                "unpause",
                "up",
                "version",
                "volumes",
                "wait",
                "watch",
            ];

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void Compose_wide_options_are_not_duplicated_on_subcommands()
        {
            Command compose = ComposeCommand.Create();
            HashSet<string> parentOptions = compose.Options
                .Select(static option => option.Name)
                .ToHashSet(StringComparer.Ordinal);

            Assert.NotEmpty(parentOptions);
            foreach (Command subcommand in compose.Subcommands)
            {
                Assert.DoesNotContain(
                    subcommand.Options,
                    option => parentOptions.Contains(option.Name));
            }
        }

        [Fact]
        public void New_operation_arguments_parse_without_opening_a_daemon()
        {
            string[][] commandLines =
            [
                ["compose", "attach", "web"],
                ["compose", "commit", "web", "example/web:debug"],
                ["compose", "cp", "web:/tmp/report", "./report"],
                ["compose", "cp", "./report", "web:/tmp/report"],
                ["compose", "create"],
                ["compose", "events", "--filter", "type=container"],
                ["compose", "export", "web", "-o", "web.tar"],
                ["compose", "images", "web", "worker"],
                ["compose", "kill", "-s", "SIGTERM"],
                ["compose", "ls"],
                ["compose", "pause"],
                ["compose", "port", "web", "8080", "--protocol", "tcp"],
                ["compose", "publish", "oci://registry.example/team/app:1"],
                ["compose", "push", "--ignore-push-failures"],
                ["compose", "restart", "web"],
                ["compose", "rm", "-f", "-v"],
                ["compose", "scale", "web=2", "worker=1"],
                ["compose", "start", "web"],
                ["compose", "stats", "--no-stream", "web"],
                ["compose", "stop", "web"],
                ["compose", "top", "--ps-args", "aux"],
                ["compose", "unpause"],
                ["compose", "version"],
                ["compose", "volumes", "web"],
                ["compose", "wait", "web"],
                ["compose", "watch", "--source-root", ".", "web"],
            ];

            foreach (string[] commandLine in commandLines)
            {
                ParseResult parsed = Root().Parse(commandLine);
                Assert.True(
                    parsed.Errors.Count == 0,
                    string.Join(Environment.NewLine, parsed.Errors));
            }
        }

        [Fact]
        public void Up_and_exec_keep_their_parity_options()
        {
            Command compose = ComposeCommand.Create();
            Command up = compose.Subcommands.Single(command => command.Name == "up");
            Command exec = compose.Subcommands.Single(command => command.Name == "exec");

            Assert.Contains(up.Options, option => option.Name == "--detach");
            Assert.DoesNotContain("not wired", up.Description, StringComparison.Ordinal);
            Assert.Contains(exec.Options, option => option.Name == "--interactive");
            Assert.Contains(exec.Options, option => option.Name == "--tty");
        }

        [Fact]
        public async Task Logs_bound_pending_lines_and_handle_carriage_returns()
        {
            StringWriter output = new();
            CliConsole console = CliConsole.Create(output, new StringWriter());
            await ComposeCommand.WriteLogsAsync(
                Logs("first\n", "second\r", "third\n", "fourth\r\n", new string('x', (16 * 1024) + 1), "tail"),
                console,
                TestContext.Current.CancellationToken);

            string[] lines = output.ToString().Split(
                [Environment.NewLine],
                StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(
                [
                    "web  | first",
                    "web  | second",
                    "web  | third",
                    "web  | fourth",
                    "web  | " + new string('x', 16 * 1024),
                    "web  | x" + "tail",
                ],
                lines);
        }

        private static async IAsyncEnumerable<ComposeLogFrame> Logs(params string[] payloads)
        {
            foreach (string payload in payloads)
            {
                yield return new ComposeLogFrame(
                    "web",
                    "web",
                    new ContainerLogFrame
                    {
                        Stream = ContainerLogSource.StandardOutput,
                        Payload = Encoding.UTF8.GetBytes(payload),
                    });
                await Task.Yield();
            }
        }

        private static RootCommand Root()
        {
            RootCommand root = new("ndocker test");
            root.Subcommands.Add(ComposeCommand.Create());
            return root;
        }
    }
}
