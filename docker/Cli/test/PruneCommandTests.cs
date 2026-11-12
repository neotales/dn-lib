using System.CommandLine;
using System.CommandLine.Parsing;

using Neotales.Docker;
using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class PruneCommandTests
    {
        [Fact]
        public void AddTo_attaches_prune_to_existing_parents()
        {
            RootCommand root = ExistingParents();

            PruneCommands.AddTo(root);

            Assert.DoesNotContain(
                root.Subcommands,
                command => command.Name == "prune");
            AssertFlags(Child(root, "network"), force: true, all: false, volumes: false);
            AssertFlags(Child(root, "volume"), force: true, all: false, volumes: false);
            AssertFlags(Child(root, "system"), force: true, all: true, volumes: true);
            AssertFlags(Child(root, "container"), force: true, all: false, volumes: false);
            AssertFlags(Child(root, "image"), force: true, all: true, volumes: false);
            Command builder = Child(root, "builder");
            AssertFlags(builder, force: true, all: true, volumes: false);
            Assert.Contains(
                "--keep-storage",
                OptionNames(Child(builder, "prune")));
            Assert.Equal(
                ["prune"],
                builder.Subcommands.Select(command => command.Name));
        }

        [Fact]
        public void AddTo_skips_missing_resource_parents()
        {
            RootCommand root = new("ndocker");

            PruneCommands.AddTo(root);

            Assert.DoesNotContain(
                root.Subcommands,
                command => command.Name is "network" or "volume" or "system" or "prune");
            Assert.Contains(root.Subcommands, command => command.Name == "builder");
            Assert.Contains(root.Subcommands, command => command.Name == "container");
            Assert.Contains(root.Subcommands, command => command.Name == "image");
        }

        [Fact]
        public void AddTo_keeps_an_existing_container_parent()
        {
            RootCommand root = new("ndocker");
            Command container = new("container", "existing");
            root.Subcommands.Add(container);

            PruneCommands.AddTo(root);

            Assert.Same(
                container,
                root.Subcommands.Single(command => command.Name == "container"));
            Assert.Equal("prune", Child(container, "prune").Name);
            Assert.Single(root.Subcommands, command => command.Name == "container");
        }

        [Fact]
        public void Created_groups_accept_host_before_prune()
        {
            RootCommand root = new("ndocker");
            PruneCommands.AddTo(root);
            ParseResult parsed = root.Parse(
            [
                "builder",
                "--host",
                "http://127.0.0.1:2375",
                "--context",
                "remote",
                "prune",
                "-f",
            ]);

            Assert.Empty(parsed.Errors);
            Assert.Equal("prune", parsed.CommandResult.Command.Name);
            Assert.Equal(
                "http://127.0.0.1:2375",
                parsed.GetValue<string>("--host"));
            Assert.Equal("remote", parsed.GetValue<string>("--context"));
        }

        [Fact]
        public void Prune_flags_parse_without_a_daemon()
        {
            RootCommand root = ExistingParents();
            PruneCommands.AddTo(root);
            ParseResult image = root.Parse(
            [
                "image",
                "prune",
                "-a",
                "-f",
                "--filter",
                "until=24h",
                "--filter",
                "label=a=b",
            ]);
            ParseResult system = root.Parse(
            [
                "system",
                "prune",
                "--all",
                "--volumes",
                "--force",
                "--filter",
                "label=keep",
            ]);
            ParseResult builder = root.Parse(
            [
                "builder",
                "prune",
                "--all",
                "--keep-storage",
                "2048",
                "--filter",
                "until=10m",
                "-f",
            ]);

            Assert.Empty(image.Errors);
            Assert.Empty(system.Errors);
            Assert.Empty(builder.Errors);
            Assert.True(image.GetValue<bool>("--all"));
            Assert.True(image.GetValue<bool>("--force"));
            Assert.Equal(
                ["until=24h", "label=a=b"],
                image.GetValue<List<string>>("--filter"));
            Assert.True(system.GetValue<bool>("--volumes"));
            Assert.Equal(2048L, builder.GetValue<long>("--keep-storage"));
            Assert.Contains("-f", Aliases(Child(Child(root, "network"), "prune"), "--force"));
            Assert.Contains("-a", Aliases(Child(Child(root, "image"), "prune"), "--all"));
        }

        [Fact]
        public void ParseFilters_builds_dockers_map()
        {
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters =
                PruneCommands.ParseFilters(
                    ["until=24h", "label=a=b", "label=c"]);

            Assert.NotNull(filters);
            Assert.Equal(["24h"], filters["until"]);
            Assert.Equal(["a=b", "c"], filters["label"]);
            Assert.Null(PruneCommands.ParseFilters(null));
            Assert.Null(PruneCommands.ParseFilters([]));
        }

        [Fact]
        public void ParseFilters_rejects_a_value_without_an_equals_sign()
        {
            ArgumentException error = Assert.Throws<ArgumentException>(
                () => PruneCommands.ParseFilters(["dangling"]));

            Assert.Contains("KEY=VALUE", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Image_prune_filters_set_dangling_from_all()
        {
            IReadOnlyDictionary<string, IReadOnlyList<string>> dangling =
                PruneCommands.ImagePruneFilters(all: false, values: null);
            IReadOnlyDictionary<string, IReadOnlyList<string>> all =
                PruneCommands.ImagePruneFilters(all: true, ["until=24h"]);

            Assert.Equal(["true"], dangling["dangling"]);
            Assert.Equal(["false"], all["dangling"]);
            Assert.Equal(["24h"], all["until"]);
        }

        [Fact]
        public void RefuseUnforced_prints_the_prompt_and_returns_one()
        {
            StringWriter output = new();
            string warning =
                "WARNING! This will remove all stopped containers.\n"
                + "Are you sure you want to continue?";

            int code = PruneCommands.RefuseUnforced(output, warning);

            Assert.Equal(1, code);
            string text = output.ToString();
            Assert.Contains(
                "WARNING! This will remove all stopped containers.",
                text,
                StringComparison.Ordinal);
            Assert.Contains(
                "Are you sure you want to continue? [y/N]",
                text,
                StringComparison.Ordinal);
        }

        [Fact]
        public void Network_prune_without_force_refuses_without_a_daemon()
        {
            RootCommand root = ExistingParents();
            PruneCommands.AddTo(root);
            ParseResult parsed = root.Parse(["network", "prune"]);
            StringWriter output = new();
            StringWriter error = new();

            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = output,
                Error = error,
            });

            Assert.Equal(1, code);
            string warning =
                "WARNING! This will remove all custom networks not used by "
                + "at least one container.";
            Assert.Contains(
                warning,
                output.ToString(),
                StringComparison.Ordinal);
            Assert.Contains(
                "Are you sure you want to continue? [y/N]",
                output.ToString(),
                StringComparison.Ordinal);
            Assert.Equal(string.Empty, error.ToString());
        }

        [Fact]
        public void System_prune_rejects_until_with_volumes()
        {
            RootCommand root = ExistingParents();
            PruneCommands.AddTo(root);
            ParseResult parsed = root.Parse(
            [
                "system",
                "prune",
                "-f",
                "--volumes",
                "--filter",
                "until=24h",
            ]);
            StringWriter error = new();

            int code = parsed.Invoke(new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = error,
            });

            Assert.Equal(1, code);
            Assert.Contains(
                "until",
                error.ToString(),
                StringComparison.Ordinal);
            Assert.Contains(
                "--volumes",
                error.ToString(),
                StringComparison.Ordinal);
        }

        [Fact]
        public void System_warning_lists_all_and_volumes()
        {
            string warning = PruneCommands.SystemWarning(
                all: true,
                volumes: true,
                filters: PruneCommands.ParseFilters(["label=keep", "until=24h"]));

            Assert.Contains(
                "all anonymous volumes not used by at least one container",
                warning,
                StringComparison.Ordinal);
            Assert.Contains(
                "all images without at least one container associated to them",
                warning,
                StringComparison.Ordinal);
            Assert.Contains("all build cache", warning, StringComparison.Ordinal);
            Assert.Contains("label=keep", warning, StringComparison.Ordinal);
            Assert.Contains("until=24h", warning, StringComparison.Ordinal);
            Assert.EndsWith("Are you sure you want to continue?", warning);
        }

        [Fact]
        public void Image_prune_prints_untagged_and_deleted_lines()
        {
            StringWriter output = new();
            CliConsole console = new(output, new StringWriter(), interactive: false);

            PruneCommands.WriteImagePrune(
                console,
                new ImagePruneResponse
                {
                    ImagesDeleted =
                    [
                        new ImageDeleteResponse { Untagged = "app:latest" },
                        new ImageDeleteResponse { Deleted = "sha256:abc" },
                        new ImageDeleteResponse
                        {
                            Untagged = "app:old",
                            Deleted = "sha256:def",
                        },
                    ],
                    SpaceReclaimed = 21800,
                });

            string text = output.ToString();
            Assert.Contains("Deleted Images:", text, StringComparison.Ordinal);
            Assert.Contains("untagged: app:latest", text, StringComparison.Ordinal);
            Assert.Contains("deleted: sha256:abc", text, StringComparison.Ordinal);
            Assert.Contains("untagged: app:old", text, StringComparison.Ordinal);
            Assert.Contains("deleted: sha256:def", text, StringComparison.Ordinal);
            Assert.Contains(
                "Total reclaimed space: 21.8kB",
                text,
                StringComparison.Ordinal);
        }

        [Fact]
        public void Reports_print_deleted_ids_and_reclaimed_space()
        {
            StringWriter containers = new();
            StringWriter networks = new();
            StringWriter cache = new();
            PruneCommands.WriteContainerPrune(
                new CliConsole(containers, new StringWriter(), interactive: false),
                new ContainerPruneResponse
                {
                    ContainersDeleted = ["abc"],
                    SpaceReclaimed = 0,
                });
            PruneCommands.WriteNetworkPrune(
                new CliConsole(networks, new StringWriter(), interactive: false),
                new NetworkPruneResponse { NetworksDeleted = ["bridge-extra"] });
            PruneCommands.WriteBuilderPrune(
                new CliConsole(cache, new StringWriter(), interactive: false),
                new BuilderPruneResponse
                {
                    CachesDeleted = [new BuildCacheRecord { Id = "cache-1" }],
                    SpaceReclaimed = 0,
                });

            Assert.Contains(
                "Deleted Containers:\nabc",
                containers.ToString().Replace("\r\n", "\n"),
                StringComparison.Ordinal);
            Assert.Contains(
                "Total reclaimed space: 0B",
                containers.ToString(),
                StringComparison.Ordinal);
            Assert.Contains(
                "Deleted Networks:\nbridge-extra",
                networks.ToString().Replace("\r\n", "\n"),
                StringComparison.Ordinal);
            Assert.DoesNotContain(
                "Total reclaimed space:",
                networks.ToString(),
                StringComparison.Ordinal);
            Assert.Contains(
                "Deleted build cache objects:\ncache-1",
                cache.ToString().Replace("\r\n", "\n"),
                StringComparison.Ordinal);
        }

        private static RootCommand ExistingParents()
        {
            RootCommand root = new("ndocker");
            root.Subcommands.Add(new Command("network", "networks"));
            root.Subcommands.Add(new Command("volume", "volumes"));
            root.Subcommands.Add(new Command("system", "system"));
            return root;
        }

        private static Command Child(Command parent, string name)
        {
            return parent.Subcommands.Single(command => command.Name == name);
        }

        private static void AssertFlags(
            Command parent,
            bool force,
            bool all,
            bool volumes)
        {
            string[] names = OptionNames(Child(parent, "prune"));
            if (force)
                Assert.Contains("--force", names);

            Assert.Contains("--filter", names);
            if (all)
                Assert.Contains("--all", names);
            else
                Assert.DoesNotContain("--all", names);

            if (volumes)
                Assert.Contains("--volumes", names);
            else
                Assert.DoesNotContain("--volumes", names);
        }

        private static string[] OptionNames(Command command)
        {
            return command.Options.Select(option => option.Name).ToArray();
        }

        private static IEnumerable<string> Aliases(Command command, string name)
        {
            return command.Options.Single(option => option.Name == name).Aliases;
        }
    }
}
