using System.CommandLine;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Entry point for the ndocker command-line host.
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// Parses arguments and runs an ndocker command.
        /// </summary>
        /// <param name="args">The command-line arguments.</param>
        /// <returns>The process exit code.</returns>
        public static int Main(string[] args)
        {
            RootCommand root = CreateRoot();
            return root.Parse(args).Invoke();
        }

        /// <summary>
        /// Creates the ndocker root command and its subcommands.
        /// </summary>
        /// <returns>The root command.</returns>
        public static RootCommand CreateRoot()
        {
            RootCommand root = new(
                "ndocker talks to the Docker Engine API. It does not shell out to docker.");
            Option<bool> rawError = new("--raw-error")
            {
                Description =
                    "Print Engine API error bodies instead of Docker CLI messages.",
                Recursive = true,
            };
            root.Options.Add(rawError);
            EngineCommands.AddTo(root);
            ContainerCommands.AddTo(root);
            ImageCommands.AddTo(root);
            ResourceCommands.AddTo(root);
            ContextWriteCommands.AddTo(root);
            SwarmCommands.AddTo(root);
            Command compose = Neotales.Docker.Cli.ComposeCommand.Create();
            compose.Subcommands.Add(ComposeBridgeCommand.Create());
            root.Subcommands.Add(compose);
            DockerAliases.AddTo(root);
            PruneCommands.AddTo(root);
            RegistryCommands.AddTo(root);
            return root;
        }
    }
}
