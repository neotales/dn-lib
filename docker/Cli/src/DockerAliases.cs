using System.CommandLine;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Docker command names that share an existing ndocker handler.
    /// </summary>
    public static class DockerAliases
    {
        /// <summary>
        /// Adds <c>container ls</c>, <c>image ls</c>, and <c>system info</c>
        /// when those parents exist or can be created without replacing a command.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            Command container = Ensure(
                root,
                "container",
                "Manage containers.");
            AddIfMissing(
                container,
                "ls",
                () => EngineCommands.ContainerListCommand("ls"));
            Command image = Ensure(
                root,
                "image",
                "Manage images.");
            AddIfMissing(
                image,
                "ls",
                () => EngineCommands.ImageListCommand("ls"));
            Command? system = Find(root, "system");
            if (system is not null)
            {
                AddIfMissing(system, "info", EngineCommands.InfoCommand);
            }
        }

        private static Command Ensure(
            RootCommand root,
            string name,
            string description)
        {
            Command? existing = Find(root, name);
            if (existing is not null)
                return existing;

            Command command = new(name, description);
            root.Subcommands.Add(command);
            return command;
        }

        private static void AddIfMissing(
            Command parent,
            string name,
            Func<Command> create)
        {
            if (parent.Subcommands.Any(command => command.Name == name))
                return;

            parent.Subcommands.Add(create());
        }

        private static Command? Find(RootCommand root, string name)
        {
            return root.Subcommands.FirstOrDefault(command => command.Name == name);
        }
    }
}
