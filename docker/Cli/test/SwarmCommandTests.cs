using System.CommandLine;
using System.Text.Json;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class SwarmCommandTests
    {
        [Fact]
        public void Root_exposes_all_requested_command_groups()
        {
            RootCommand root = CreateSwarmRoot();
            string[] names = root.Subcommands
                .Select(static command => command.Name)
                .ToArray();

            Assert.Contains("swarm", names);
            Assert.Contains("service", names);
            Assert.Contains("node", names);
            Assert.Contains("secret", names);
            Assert.Contains("config", names);
            Assert.Contains("stack", names);
        }

        [Fact]
        public void Service_rollback_parses_without_a_daemon()
        {
            Command service = FindCommand(CreateSwarmRoot(), "service");
            string[] names = service.Subcommands
                .Select(static command => command.Name)
                .ToArray();

            Assert.Contains("create", names);
            Assert.Contains("scale", names);
            Assert.Contains("update", names);
            Assert.Contains("rollback", names);

            ParseResult parsed = CreateSwarmRoot().Parse(
            [
                "service",
                "rollback",
                "-H",
                "unix:///tmp/ndocker.sock",
                "--context",
                "test",
                "web",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("rollback", parsed.CommandResult.Command.Name);
        }

        [Fact]
        public void Stack_config_renders_json_without_a_daemon()
        {
            string directory = Directory.CreateTempSubdirectory(
                "ndocker-stack-").FullName;
            try
            {
                string yaml = """
                    version: "3.8"
                    services:
                      web:
                        image: nginx:alpine
                        deploy:
                          replicas: 2
                    """;
                File.WriteAllText(Path.Combine(directory, "compose.yaml"), yaml);
                (int code, string output, string error) = Invoke(
                [
                    "stack",
                    "config",
                    "--project-directory",
                    directory,
                    "--project-name",
                    "ndocker-test",
                    "--format",
                    "json",
                ]);

                Assert.True(code == 0, $"exit {code}: {error}");
                Assert.Contains("\"web\"", output, StringComparison.Ordinal);
                Assert.Contains("\"replicas\"", output, StringComparison.Ordinal);
                Assert.True(string.IsNullOrWhiteSpace(error));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public void Connection_options_parse_on_daemon_commands()
        {
            ParseResult parsed = CreateSwarmRoot().Parse(
                ["service", "ls", "-H", "unix:///tmp/ndocker-test.sock", "--context", "test"]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("ls", parsed.CommandResult.Command.Name);
        }

        [Fact]
        public void Swarm_help_pages_exit_without_a_daemon()
        {
            string[][] commands =
            [
                ["swarm", "init", "--help"],
                ["service", "create", "--help"],
                ["node", "update", "--help"],
                ["secret", "create", "--help"],
                ["config", "create", "--help"],
                ["stack", "deploy", "--help"],
            ];

            foreach (string[] args in commands)
            {
                ParseResult parsed = CreateSwarmRoot().Parse(args);
                Assert.Equal(0, InvokeQuiet(parsed));
            }
        }

        [Fact]
        public void Service_list_prints_docker_columns()
        {
            SwarmServiceResponse replicated = JsonSerializer.Deserialize<SwarmServiceResponse>(
                """
                {
                  "ID": "abcdefghijklmnopqrstuvwxyz",
                  "Spec": {
                    "Name": "web",
                    "TaskTemplate": {
                      "ContainerSpec": { "Image": "nginx:alpine" }
                    },
                    "Mode": { "Replicated": { "Replicas": 3 } }
                  },
                  "Endpoint": {
                    "Ports": [
                      {
                        "Protocol": "tcp",
                        "TargetPort": 80,
                        "PublishedPort": 8080
                      }
                    ]
                  },
                  "ServiceStatus": { "RunningTasks": 1, "DesiredTasks": 3 }
                }
                """)!;
            SwarmServiceResponse global = JsonSerializer.Deserialize<SwarmServiceResponse>(
                """
                {
                  "ID": "globalid0123456789abcdef",
                  "Spec": {
                    "Name": "logger",
                    "TaskTemplate": {
                      "ContainerSpec": { "Image": "fluentd:latest" }
                    },
                    "Mode": { "Global": {} }
                  }
                }
                """)!;
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            SwarmCommands.WriteServices(console, [replicated, global]);

            string[] lines = Lines(output.ToString());
            Assert.Equal(3, lines.Length);
            AssertColumnOrder(
                lines[0],
                ["ID", "NAME", "MODE", "REPLICAS", "IMAGE", "PORTS"]);
            Assert.Contains("abcdefghijkl", lines[1], StringComparison.Ordinal);
            Assert.Contains("web", lines[1], StringComparison.Ordinal);
            Assert.Contains("replicated", lines[1], StringComparison.Ordinal);
            Assert.Contains("nginx:alpine", lines[1], StringComparison.Ordinal);
            Assert.DoesNotContain(
                "abcdefghijklmnopqrstuvwxyz",
                lines[1],
                StringComparison.Ordinal);
            Assert.Contains("replicated   1/3", lines[1], StringComparison.Ordinal);
            Assert.Contains("*:8080->80/tcp", lines[1], StringComparison.Ordinal);
            Assert.Contains("globalid0123", lines[2], StringComparison.Ordinal);
            Assert.Contains("logger", lines[2], StringComparison.Ordinal);
            Assert.Contains("fluentd:latest", lines[2], StringComparison.Ordinal);
            Assert.True(Gap(lines[1], "abcdefghijkl", "web") >= 3);
        }

        [Fact]
        public void Node_list_prints_docker_columns()
        {
            SwarmNodeResponse leader = JsonSerializer.Deserialize<SwarmNodeResponse>(
                """
                {
                  "ID": "nodeid0123456789abcdef",
                  "Spec": { "Hostname": "mgr-1", "Availability": "active" },
                  "Status": { "State": "ready" },
                  "ManagerStatus": { "Leader": true, "Reachability": "reachable" },
                  "Description": { "Engine": { "EngineVersion": "27.1.1" } }
                }
                """)!;
            SwarmNodeResponse worker = JsonSerializer.Deserialize<SwarmNodeResponse>(
                """
                {
                  "ID": "worker0123456789abcdef",
                  "Spec": { "Hostname": "wrk-1", "Availability": "drain" },
                  "Status": { "State": "down" },
                  "Description": { "Engine": { "Version": "27.0.0" } }
                }
                """)!;
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            SwarmCommands.WriteNodes(console, [leader, worker]);

            string[] lines = Lines(output.ToString());
            Assert.Equal(3, lines.Length);
            AssertColumnOrder(
                lines[0],
                [
                    "ID",
                    "HOSTNAME",
                    "STATUS",
                    "AVAILABILITY",
                    "MANAGER STATUS",
                    "ENGINE VERSION",
                ]);
            Assert.Contains("nodeid012345", lines[1], StringComparison.Ordinal);
            Assert.Contains("mgr-1", lines[1], StringComparison.Ordinal);
            Assert.Contains("ready", lines[1], StringComparison.Ordinal);
            Assert.Contains("active", lines[1], StringComparison.Ordinal);
            Assert.Contains("Leader", lines[1], StringComparison.Ordinal);
            Assert.Contains("27.1.1", lines[1], StringComparison.Ordinal);
            Assert.DoesNotContain("reachable", lines[1], StringComparison.Ordinal);
            Assert.Contains("worker012345", lines[2], StringComparison.Ordinal);
            Assert.Contains("wrk-1", lines[2], StringComparison.Ordinal);
            Assert.Contains("down", lines[2], StringComparison.Ordinal);
            Assert.Contains("drain", lines[2], StringComparison.Ordinal);
            Assert.Contains("27.0.0", lines[2], StringComparison.Ordinal);
            Assert.DoesNotContain("Leader", lines[2], StringComparison.Ordinal);
            string written = JsonSerializer.Serialize(leader);
            using JsonDocument document = JsonDocument.Parse(written);
            Assert.Equal(
                ["ID", "Version", "Spec"],
                document.RootElement.EnumerateObject()
                    .Select(property => property.Name)
                    .ToArray());
        }

        [Fact]
        public void Secret_and_config_lists_print_docker_columns()
        {
            SecretResponse secret = JsonSerializer.Deserialize<SecretResponse>(
                """
                {
                  "ID": "secret0123456789abcdef",
                  "CreatedAt": "2010-01-01T00:00:00.000000000Z",
                  "UpdatedAt": "2010-06-01T00:00:00.000000000Z",
                  "Spec": {
                    "Name": "db-password",
                    "Driver": { "Name": "vault" }
                  }
                }
                """)!;
            ConfigResponse config = JsonSerializer.Deserialize<ConfigResponse>(
                """
                {
                  "ID": "config0123456789abcdef",
                  "CreatedAt": "2010-01-01T00:00:00Z",
                  "UpdatedAt": "2010-06-01T00:00:00Z",
                  "Spec": { "Name": "app-config" }
                }
                """)!;
            StringWriter secrets = new();
            StringWriter configs = new();
            SwarmCommands.WriteSecrets(
                new CliConsole(secrets, new StringWriter(), interactive: false),
                [secret]);
            SwarmCommands.WriteConfigs(
                new CliConsole(configs, new StringWriter(), interactive: false),
                [config]);

            string[] secretLines = Lines(secrets.ToString());
            string[] configLines = Lines(configs.ToString());
            AssertColumnOrder(
                secretLines[0],
                ["ID", "NAME", "DRIVER", "CREATED", "UPDATED"]);
            AssertColumnOrder(
                configLines[0],
                ["ID", "NAME", "CREATED", "UPDATED"]);
            Assert.Contains("secret012345", secretLines[1], StringComparison.Ordinal);
            Assert.Contains("db-password", secretLines[1], StringComparison.Ordinal);
            Assert.Contains("ago", secretLines[1], StringComparison.Ordinal);
            Assert.Contains("vault", secretLines[1], StringComparison.Ordinal);
            Assert.DoesNotContain("DRIVER", configLines[0], StringComparison.Ordinal);
            Assert.Contains("config012345", configLines[1], StringComparison.Ordinal);
            Assert.Contains("app-config", configLines[1], StringComparison.Ordinal);
            Assert.Contains("ago", configLines[1], StringComparison.Ordinal);
            string written = JsonSerializer.Serialize(secret);
            using JsonDocument document = JsonDocument.Parse(written);
            Assert.Equal(
                ["ID", "Version", "Spec"],
                document.RootElement.EnumerateObject()
                    .Select(property => property.Name)
                    .ToArray());
        }

        [Fact]
        public void Service_ps_prints_docker_columns()
        {
            TaskResponse task = new()
            {
                Id = "taskid0123456789abcdef",
                ServiceId = "svcnotshown0123456789",
                NodeId = "nodeid0123456789extra",
                Slot = 1,
                Status = new DockerTaskStatus
                {
                    State = "running",
                    Message = "started",
                    Error = "pull access denied",
                },
            };
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            SwarmCommands.WriteTasks(console, [task]);

            string[] lines = Lines(output.ToString());
            Assert.Equal(2, lines.Length);
            AssertColumnOrder(
                lines[0],
                [
                    "ID",
                    "NAME",
                    "IMAGE",
                    "NODE",
                    "DESIRED STATE",
                    "CURRENT STATE",
                    "ERROR",
                    "PORTS",
                ]);
            Assert.Contains("taskid012345", lines[1], StringComparison.Ordinal);
            Assert.Contains("nodeid012345", lines[1], StringComparison.Ordinal);
            Assert.Contains("running", lines[1], StringComparison.Ordinal);
            Assert.Contains("pull access denied", lines[1], StringComparison.Ordinal);
            Assert.DoesNotContain("svcnotshown", lines[1], StringComparison.Ordinal);
            Assert.DoesNotContain("started", lines[1], StringComparison.Ordinal);
            int name = lines[1].IndexOf(
                "taskid012345",
                "taskid012345".Length,
                StringComparison.Ordinal);
            Assert.True(name > 0, lines[1]);
        }

        [Fact]
        public void Stack_list_counts_services()
        {
            SwarmServiceResponse first = JsonSerializer.Deserialize<SwarmServiceResponse>(
                """
                {
                  "ID": "svc1",
                  "Spec": {
                    "Name": "web",
                    "Labels": { "com.docker.stack.namespace": "demo" }
                  }
                }
                """)!;
            SwarmServiceResponse second = JsonSerializer.Deserialize<SwarmServiceResponse>(
                """
                {
                  "ID": "svc2",
                  "Spec": {
                    "Name": "db",
                    "Labels": { "com.docker.stack.namespace": "demo" }
                  }
                }
                """)!;
            SwarmServiceResponse other = JsonSerializer.Deserialize<SwarmServiceResponse>(
                """
                {
                  "ID": "svc3",
                  "Spec": {
                    "Name": "job",
                    "Labels": { "com.docker.stack.namespace": "other" }
                  }
                }
                """)!;
            StringWriter output = new();

            SwarmCommands.WriteStacks(
                new CliConsole(output, new StringWriter(), interactive: false),
                [other, first, second]);

            string text = output.ToString();
            Assert.Contains("NAME", text, StringComparison.Ordinal);
            Assert.Contains("SERVICES", text, StringComparison.Ordinal);
            Assert.Contains("demo", text, StringComparison.Ordinal);
            Assert.Contains('2', text);
            Assert.Contains("other", text, StringComparison.Ordinal);
        }

        private static RootCommand CreateSwarmRoot()
        {
            RootCommand root = new("ndocker Swarm test");
            SwarmCommands.AddTo(root);
            return root;
        }

        private static Command FindCommand(Command parent, string name)
        {
            return parent.Subcommands.Single(command => command.Name == name);
        }

        private static (int code, string output, string error) Invoke(string[] args)
        {
            ParseResult parsed = CreateSwarmRoot().Parse(args);
            StringWriter output = new();
            StringWriter error = new();
            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = output,
                Error = error,
            });
            return (code, output.ToString(), error.ToString());
        }

        private static int InvokeQuiet(ParseResult parsed)
        {
            return parsed.Invoke(new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = new StringWriter(),
            });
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
