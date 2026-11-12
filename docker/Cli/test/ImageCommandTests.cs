using System.CommandLine;
using System.CommandLine.Parsing;
using System.Formats.Tar;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class ImageCommandTests
    {
        private static readonly string[] imageCommands =
        [
            "build",
            "history",
            "import",
            "load",
            "push",
            "rmi",
            "save",
            "tag",
            "search",
        ];

        [Fact]
        public void Root_registers_image_commands_once()
        {
            RootCommand root = Program.CreateRoot();
            string[] names = root.Subcommands.Select(command => command.Name).ToArray();

            Assert.Equal(1, names.Count(name => name == "images"));
            Assert.Equal(1, names.Count(name => name == "pull"));
            foreach (string name in imageCommands)
                Assert.Equal(1, names.Count(candidate => candidate == name));
        }

        [Fact]
        public void Root_omits_buildx_and_keeps_builder_prune()
        {
            RootCommand root = Program.CreateRoot();
            string[] names = root.Subcommands.Select(command => command.Name).ToArray();

            Assert.DoesNotContain("prune", names);
            Assert.DoesNotContain("buildx", names);
            Assert.DoesNotContain("bake", names);
            Command builder = root.Subcommands.Single(
                command => command.Name == "builder");
            Assert.Contains(
                builder.Subcommands,
                command => command.Name == "prune");
        }

        [Theory]
        [InlineData("build")]
        [InlineData("history")]
        [InlineData("import")]
        [InlineData("load")]
        [InlineData("push")]
        [InlineData("rmi")]
        [InlineData("save")]
        [InlineData("tag")]
        [InlineData("search")]
        public void Image_help_exits_zero(string name)
        {
            ParseResult parsed = Program.CreateRoot().Parse([name, "--help"]);

            int code = InvokeQuiet(parsed);

            Assert.Equal(0, code);
        }

        [Theory]
        [InlineData("build")]
        [InlineData("history")]
        [InlineData("import")]
        [InlineData("load")]
        [InlineData("push")]
        [InlineData("rmi")]
        [InlineData("save")]
        [InlineData("tag")]
        [InlineData("search")]
        public void Image_command_requires_its_positional_arguments(string name)
        {
            ParseResult parsed = Program.CreateRoot().Parse([name]);

            Assert.NotEmpty(parsed.Errors);
        }

        [Fact]
        public void Build_exposes_only_options_backed_by_the_parameter_model()
        {
            RootCommand root = Program.CreateRoot();
            Command command = FindCommand(root, "build");
            string[] options = OptionNames(command);

            Assert.Contains("--file", options);
            Assert.Contains("--tag", options);
            Assert.Contains("--target", options);
            Assert.Contains("--platform", options);
            Assert.Contains("--no-cache", options);
            Assert.Contains("--pull", options);
            Assert.Contains("--rm", options);
            Assert.Contains("--force-rm", options);
            Assert.Contains("--quiet", options);
            Assert.Contains("--build-arg", options);
            Assert.Contains("--label", options);
            Assert.Contains("--cache-from", options);
            Assert.DoesNotContain("--network", options);
            Assert.DoesNotContain("--secret", options);
            Assert.DoesNotContain("--ssh", options);
        }

        [Fact]
        public void Build_options_and_context_parse_without_a_daemon()
        {
            ParseResult parsed = Program.CreateRoot().Parse(
            [
                "build",
                "--file",
                "docker/Dockerfile",
                "--tag",
                "example:latest",
                "--target",
                "runtime",
                "--platform",
                "linux/amd64",
                "--no-cache",
                "--pull",
                "--force-rm",
                "--build-arg",
                "VERSION=1.0",
                "--build-arg",
                "BUILD=debug",
                "--label",
                "org.example=true",
                "--cache-from",
                "example/cache:latest",
                "context",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("build", parsed.CommandResult.Command.Name);
            Assert.Equal("context", parsed.GetValue<string>("context"));
            Assert.True(parsed.GetValue<bool>("--rm"));
            Assert.Equal(
                ["VERSION=1.0", "BUILD=debug"],
                parsed.GetValue<string[]>("--build-arg") ?? []);
        }

        [Fact]
        public void Management_commands_expose_their_model_backed_options()
        {
            RootCommand root = Program.CreateRoot();

            Assert.Contains("--quiet", OptionNames(FindCommand(root, "load")));
            Assert.Contains("--force", OptionNames(FindCommand(root, "rmi")));
            Assert.Contains("--no-prune", OptionNames(FindCommand(root, "rmi")));
            Assert.Contains("--platform", OptionNames(FindCommand(root, "save")));
            Assert.Contains("--force", OptionNames(FindCommand(root, "tag")));
            Assert.Contains("--limit", OptionNames(FindCommand(root, "search")));
        }

        [Fact]
        public async Task Build_archive_applies_dockerignore_patterns()
        {
            string root = Path.Combine(Path.GetTempPath(), $"image-ignore-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            string archivePath = string.Empty;
            try
            {
                File.WriteAllText(Path.Combine(root, ".dockerignore"), "*.tmp");
                File.WriteAllText(Path.Combine(root, "Dockerfile"), "FROM scratch");
                File.WriteAllText(Path.Combine(root, "keep.txt"), "keep");
                File.WriteAllText(Path.Combine(root, "drop.tmp"), "drop");
                archivePath = await Neotales.Docker.Cli.ImageCommands.CreateBuildArchiveAsync(
                    root,
                    null,
                    TestContext.Current.CancellationToken);
                await using var archive = File.OpenRead(archivePath);
                using var reader = new TarReader(archive);
                List<string> names = [];
                TarEntry? entry;
                while ((entry = reader.GetNextEntry()) is not null)
                    names.Add(entry.Name);

                Assert.Contains("keep.txt", names);
                Assert.DoesNotContain("drop.tmp", names);
            }
            finally
            {
                if (archivePath.Length > 0)
                    File.Delete(archivePath);
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Search_matches_the_docker_table()
        {
            StringWriter output = new();
            Neotales.Docker.Cli.ImageCommands.WriteSearchResults(
                new CliConsole(output, new StringWriter(), interactive: false),
                [
                    new ImageSearchResponse
                    {
                        Name = "library/busybox",
                        Description = new string('d', 50),
                        StarCount = 2800,
                        IsOfficial = true,
                        IsAutomated = true,
                    },
                ]);

            string text = output.ToString();
            Assert.Contains(
                "NAME",
                text,
                StringComparison.Ordinal);
            Assert.Contains("OFFICIAL", text, StringComparison.Ordinal);
            Assert.DoesNotContain("AUTOMATED", text, StringComparison.Ordinal);
            Assert.Contains("[OK]", text, StringComparison.Ordinal);
            Assert.Contains(new string('d', 42) + "...", text, StringComparison.Ordinal);
            Assert.DoesNotContain(new string('d', 50), text, StringComparison.Ordinal);
        }

        [Fact]
        public void History_and_push_skip_options_without_model_fields()
        {
            RootCommand root = Program.CreateRoot();

            string[] history = OptionNames(FindCommand(root, "history"));
            string[] push = OptionNames(FindCommand(root, "push"));

            Assert.Equal(
                ["--context", "--host"],
                history.Order(StringComparer.Ordinal));
            Assert.Equal(
                ["--context", "--host"],
                push.Order(StringComparer.Ordinal));
        }

        [Fact]
        public void Every_image_command_accepts_host_and_context()
        {
            RootCommand root = Program.CreateRoot();
            foreach (string name in imageCommands)
            {
                Command command = FindCommand(root, name);
                Assert.Contains("--host", OptionNames(command));
                Assert.Contains("--context", OptionNames(command));
            }
        }

        [Fact]
        public void Rmi_uses_the_docker_image_remove_name()
        {
            RootCommand root = Program.CreateRoot();

            Command command = FindCommand(root, "rmi");

            Assert.Equal("rmi", command.Name);
        }

        private static Command FindCommand(RootCommand root, string name)
        {
            return root.Subcommands.Single(command => command.Name == name);
        }

        private static string[] OptionNames(Command command)
        {
            return command.Options.Select(option => option.Name).ToArray();
        }

        private static int InvokeQuiet(ParseResult parsed)
        {
            return parsed.Invoke(new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = new StringWriter(),
            });
        }
    }
}
