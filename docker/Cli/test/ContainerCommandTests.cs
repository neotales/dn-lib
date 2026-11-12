using System.CommandLine;
using System.CommandLine.Parsing;
using System.Formats.Tar;
using System.Text;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ContainerCommandTests
    {
        private static readonly string[] expectedCommands =
        [
            "run",
            "create",
            "start",
            "stop",
            "restart",
            "rm",
            "rename",
            "kill",
            "pause",
            "unpause",
            "wait",
            "update",
            "logs",
            "stats",
            "top",
            "port",
            "diff",
            "attach",
            "export",
            "commit",
            "cp",
            "checkpoint",
        ];

        [Fact]
        public void AddTo_adds_only_the_supported_container_commands()
        {
            RootCommand root = CreateRoot();

            Assert.Equal(
                expectedCommands,
                root.Subcommands.Select(command => command.Name));
            Assert.DoesNotContain("prune", root.Subcommands.Select(command => command.Name));
        }

        [Fact]
        public void Every_container_command_help_exits_zero()
        {
            foreach (string commandName in expectedCommands)
            {
                ParseResult parsed = CreateRoot().Parse([commandName, "--help"]);
                int code = parsed.Invoke(new InvocationConfiguration
                {
                    Output = new StringWriter(),
                    Error = new StringWriter(),
                });

                Assert.True(code == 0, $"{commandName} --help returned {code}.");
            }
        }

        [Fact]
        public void Checkpoint_subcommands_parse_without_a_daemon()
        {
            RootCommand root = CreateRoot();
            Command checkpoint = root.Subcommands.Single(
                command => command.Name == "checkpoint");
            Assert.Equal(
                ["create", "ls", "rm"],
                checkpoint.Subcommands.Select(command => command.Name));

            ParseResult parsed = root.Parse(
                ["checkpoint", "create", "--leave-running", "web", "saved"]);
            Assert.Empty(parsed.Errors);
            Assert.Equal("create", parsed.CommandResult.Command.Name);
            Assert.Contains(
                parsed.Tokens,
                token => token.Type == TokenType.Option
                    && token.Value == "--leave-running");
        }

        [Fact]
        public void Leave_running_inverts_the_checkpoint_exit_request()
        {
            Assert.False(ContainerCommands.CheckpointExit(leaveRunning: true));
            Assert.True(ContainerCommands.CheckpointExit(leaveRunning: false));
        }

        [Fact]
        public void Checkpoint_list_prints_the_docker_table()
        {
            StringWriter output = new();
            ContainerCommands.WriteCheckpoints(
                new CliConsole(output, new StringWriter(), interactive: false),
                [new ContainerCheckpointResponse { Name = "saved" }]);

            string text = output.ToString();
            Assert.Contains("CHECKPOINT NAME", text, StringComparison.Ordinal);
            Assert.Contains("saved", text, StringComparison.Ordinal);
        }

        [Fact]
        public void Start_parses_checkpoint_restore_options()
        {
            Command start = CreateRoot().Subcommands.Single(
                command => command.Name == "start");

            Assert.Contains(start.Options, option => option.Name == "checkpoint");
            Assert.Contains(start.Options, option => option.Name == "checkpoint-dir");
            Assert.Contains(start.Options, option => option.Name == "detach-keys");

            ParseResult parsed = CreateRoot().Parse(
            [
                "start",
                "--detach-keys",
                "ctrl-c",
                "--checkpoint",
                "saved",
                "--checkpoint-dir",
                "/tmp/criu",
                "web",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("start", parsed.CommandResult.Command.Name);
            Assert.Contains(
                parsed.Tokens,
                token => token.Type == TokenType.Option && token.Value == "--checkpoint");
            Assert.Contains(
                parsed.Tokens,
                token => token.Type == TokenType.Argument && token.Value == "web");
        }

        [Fact]
        public void Missing_required_container_argument_fails_without_a_daemon()
        {
            StringWriter output = new();
            StringWriter error = new();
            ParseResult parsed = CreateRoot().Parse(["start"]);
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
        public void Commands_accept_host_and_context_options()
        {
            ParseResult parsed = CreateRoot().Parse(
                ["start", "-H", "unix:///tmp/docker.sock", "--context", "remote", "web"]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("start", parsed.CommandResult.Command.Name);
            Option<string?> host = parsed.CommandResult.Command.Options
                .Cast<Option<string?>>()
                .Single(option => option.Name == "host");
            Option<string?> context = parsed.CommandResult.Command.Options
                .Cast<Option<string?>>()
                .Single(option => option.Name == "context");
            Assert.Equal("unix:///tmp/docker.sock", parsed.GetValue(host));
            Assert.Equal("remote", parsed.GetValue(context));
        }

        [Fact]
        public void Run_parses_create_options_and_container_command()
        {
            ParseResult parsed = CreateRoot().Parse(
            [
                "run",
                "--name",
                "web",
                "--env",
                "APP=production",
                "--publish",
                "8080:80",
                "--volume",
                "/tmp:/data",
                "--memory",
                "512m",
                "--health-cmd",
                "curl localhost",
                "-it",
                "nginx:alpine",
                "nginx",
                "-g",
                "daemon off;",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("run", parsed.CommandResult.Command.Name);
            Argument<string[]> command = parsed.CommandResult.Command.Arguments
                .OfType<Argument<string[]>>()
                .Single(argument => argument.Name == "command");
            Assert.Equal(
                ["nginx", "-g", "daemon off;"],
                parsed.GetValue(command) ?? []);
        }

        [Fact]
        public void Cp_parses_archive_and_container_paths()
        {
            ParseResult parsed = CreateRoot().Parse(
                ["cp", "-a", "web:/etc/nginx/nginx.conf", "./nginx.conf"]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("cp", parsed.CommandResult.Command.Name);
            Assert.Contains(
                parsed.Tokens,
                token => token.Type == TokenType.Argument
                    && token.Value == "web:/etc/nginx/nginx.conf");
        }

        [Fact]
        public async Task Cp_extraction_rejects_a_final_component_symlink()
        {
            if (OperatingSystem.IsWindows())
                return;

            using TempDirectory directory = new();
            string destinationDirectory = Path.Combine(directory.Path, "destination");
            string outside = Path.Combine(directory.Path, "outside.txt");
            string destination = Path.Combine(destinationDirectory, "payload");
            Directory.CreateDirectory(destinationDirectory);
            await File.WriteAllTextAsync(
                outside,
                "original",
                TestContext.Current.CancellationToken);
            File.CreateSymbolicLink(destination, outside);

            using MemoryStream archive = CreateArchive("payload/payload", "overwritten");
            using ContainerArchiveResponse response = new()
            {
                Stat = new ContainerPathStatResponse
                {
                    Name = "payload",
                    Mode = 0x8000,
                },
                Stream = archive,
            };

            DockerConfigurationException error = await Assert.ThrowsAsync<DockerConfigurationException>(
                () => ContainerCommands.ExtractArchiveForTest(
                    response,
                    destination,
                    copyContents: false,
                    preserveIds: false,
                    TestContext.Current.CancellationToken));

            Assert.Contains("symbolic link", error.Message, StringComparison.Ordinal);
            Assert.Equal(
                "original",
                await File.ReadAllTextAsync(outside, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task Cp_upload_archive_streams_to_a_file_and_cleans_up()
        {
            if (OperatingSystem.IsWindows())
                return;

            using TempDirectory directory = new();
            string source = Path.Combine(directory.Path, "large.bin");
            await File.WriteAllBytesAsync(
                source,
                new byte[2 * 1024 * 1024],
                TestContext.Current.CancellationToken);
            string? archivePath = null;

            await ContainerCommands.WithUploadArchiveForTestAsync(
                source,
                path =>
                {
                    archivePath = path;
                    Assert.True(File.Exists(path));
                    Assert.True(new FileInfo(path).Length > new FileInfo(source).Length);
                    using FileStream stream = File.OpenRead(path);
                    using TarReader reader = new(stream);
                    TarEntry? entry = reader.GetNextEntry();
                    Assert.Equal("large.bin", entry?.Name);
                    Assert.Equal(TarEntryType.RegularFile, entry?.EntryType);
                    return Task.CompletedTask;
                },
                TestContext.Current.CancellationToken);

            Assert.NotNull(archivePath);
            Assert.False(File.Exists(archivePath));
        }

        [Fact]
        public void Lifecycle_commands_parse_multiple_containers()
        {
            ParseResult parsed = CreateRoot().Parse(
                ["stop", "-t", "15", "-s", "SIGTERM", "web", "worker"]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("stop", parsed.CommandResult.Command.Name);
            Assert.Contains(
                parsed.Tokens,
                token => token.Type == TokenType.Argument && token.Value == "worker");
        }

        [Theory]
        [InlineData(0, "C")]
        [InlineData(1, "A")]
        [InlineData(2, "D")]
        [InlineData(3, "?")]
        public void Diff_kind_matches_the_docker_cli(int kind, string letter)
        {
            Assert.Equal(letter, ContainerCommands.DiffKind(kind));
        }

        [Fact]
        public void Port_prints_published_endpoints()
        {
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);
            ContainerInspectResponse inspected = new()
            {
                NetworkSettings = new ContainerNetworkSettingsResponse
                {
                    Ports = new Dictionary<string, IReadOnlyList<ContainerPortBinding>?>
                    {
                        ["80/tcp"] =
                        [
                            new ContainerPortBinding
                            {
                                HostIp = "0.0.0.0",
                                HostPort = "8080",
                            },
                            new ContainerPortBinding
                            {
                                HostIp = "::1",
                                HostPort = "8080",
                            },
                            new ContainerPortBinding
                            {
                                HostPort = "9090",
                            },
                        ],
                    },
                },
            };

            ContainerCommands.WritePorts(console, inspected, "80");

            Assert.Equal(
                "80/tcp -> 0.0.0.0:8080" + Environment.NewLine
                + "80/tcp -> [::1]:8080" + Environment.NewLine
                + "80/tcp -> 0.0.0.0:9090" + Environment.NewLine,
                output.ToString());
        }

        [Fact]
        public void Port_prints_nothing_when_a_binding_is_missing()
        {
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);
            ContainerInspectResponse inspected = new()
            {
                NetworkSettings = new ContainerNetworkSettingsResponse
                {
                    Ports = new Dictionary<string, IReadOnlyList<ContainerPortBinding>?>
                    {
                        ["80/tcp"] = null,
                        ["53/udp"] =
                        [
                            new ContainerPortBinding
                            {
                                HostIp = "127.0.0.1",
                            },
                        ],
                    },
                },
            };

            ContainerCommands.WritePorts(console, inspected, "80");
            ContainerCommands.WritePorts(console, inspected, "53/udp");
            ContainerCommands.WritePorts(console, inspected, "443");

            Assert.Equal(string.Empty, output.ToString());
        }

        private static MemoryStream CreateArchive(string name, string contents)
        {
            MemoryStream output = new();
            using (TarWriter writer = new(
                output,
                TarEntryFormat.Pax,
                leaveOpen: true))
            {
                byte[] data = Encoding.UTF8.GetBytes(contents);
                using MemoryStream input = new(data, writable: false);
                PaxTarEntry entry = new(TarEntryType.RegularFile, name)
                {
                    DataStream = input,
                };
                writer.WriteEntry(entry);
            }

            output.Position = 0;
            return output;
        }

        private static RootCommand CreateRoot()
        {
            RootCommand root = new("Container command test root.");
            ContainerCommands.AddTo(root);
            return root;
        }

        private sealed class TempDirectory : IDisposable
        {
            public TempDirectory()
            {
                this.Path = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    "ndocker-test-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(this.Path);
            }

            public string Path
            {
                get;
            }

            public void Dispose()
            {
                Directory.Delete(this.Path, recursive: true);
            }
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
    }
}
