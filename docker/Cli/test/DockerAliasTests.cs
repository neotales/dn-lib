using System.CommandLine;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class DockerAliasTests
    {
        [Fact]
        public void Root_exposes_docker_list_and_event_aliases()
        {
            RootCommand root = Program.CreateRoot();

            Command container = Find(root, "container");
            Command image = Find(root, "image");
            Command system = Find(root, "system");
            Command events = Find(root, "events");

            Assert.Contains(container.Subcommands, command => command.Name == "ls");
            Assert.Contains(image.Subcommands, command => command.Name == "ls");
            Assert.Contains(system.Subcommands, command => command.Name == "info");
            Assert.Contains(events.Options, option => HasName(option, "since"));
            Assert.Contains(events.Options, option => HasName(option, "host"));
        }

        [Fact]
        public void Container_ls_accepts_the_same_all_flag_as_ps()
        {
            ParseResult parsed = Program.CreateRoot().Parse(
                ["container", "ls", "--all"]);

            Assert.Empty(parsed.Errors);
        }

        private static bool HasName(Option option, string name)
        {
            if (option.Name == name || option.Name == "--" + name)
                return true;

            return option.Aliases.Contains("--" + name)
                || option.Aliases.Contains("-" + name);
        }

        private static Command Find(RootCommand root, string name)
        {
            return root.Subcommands.Single(command => command.Name == name);
        }
    }
}
