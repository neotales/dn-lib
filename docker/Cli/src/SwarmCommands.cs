using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Neotales.Docker.Cli.Compose;
using Neotales.Docker.Cli.Console;
using Neotales.Docker.Compose;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Swarm, service, node, secret, config, and stack commands.
    /// </summary>
    public static class SwarmCommands
    {
        private const string StackNamespaceLabel = "com.docker.stack.namespace";

        /// <summary>
        /// The one serializer configuration this command family uses.
        /// </summary>
        private static readonly JsonSerializerOptions jsonOptions =
            new()
            {
                WriteIndented = true,
                NewLine = "\n",
            };

        /// <summary>
        /// Adds Swarm commands to <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            root.Subcommands.Add(SwarmCommand());
            root.Subcommands.Add(ServiceCommand());
            root.Subcommands.Add(NodeCommand());
            root.Subcommands.Add(SecretCommand());
            root.Subcommands.Add(ConfigCommand());
            root.Subcommands.Add(StackCommand());
        }

        private static Command SwarmCommand()
        {
            Command command = new("swarm", "Manage Docker Swarm.");
            command.Subcommands.Add(SwarmInitCommand());
            command.Subcommands.Add(SwarmJoinCommand());
            command.Subcommands.Add(SwarmLeaveCommand());
            command.Subcommands.Add(SwarmUnlockCommand());
            command.Subcommands.Add(SwarmUnlockKeyCommand());
            command.Subcommands.Add(SwarmUpdateCommand());
            command.Subcommands.Add(SwarmInspectCommand());
            return command;
        }

        private static Command SwarmInitCommand()
        {
            Command command = new("init", "Initialize a Swarm.");
            Option<string?> listenAddress = new("--listen-addr")
            {
                Description = "Manager listen address.",
            };
            Option<string?> advertiseAddress = new("--advertise-addr")
            {
                Description = "Manager advertise address.",
            };
            command.Options.Add(listenAddress);
            command.Options.Add(advertiseAddress);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SwarmInitAsync(
                        console,
                        host,
                        context,
                        parseResult.GetValue(listenAddress),
                        parseResult.GetValue(advertiseAddress),
                        cancellationToken));
            return command;
        }

        private static Command SwarmJoinCommand()
        {
            Command command = new("join", "Join the local engine to a Swarm.");
            Argument<string?> tokenArgument = new("token")
            {
                Description = "Swarm join token.",
                Arity = ArgumentArity.ZeroOrOne,
            };
            Option<string?> tokenOption = new("--token")
            {
                Description = "Swarm join token.",
            };
            Option<string?> listenAddress = new("--listen-addr")
            {
                Description = "Local listen address used while joining.",
            };
            Option<string?> advertiseAddress = new("--advertise-addr")
            {
                Description = "Advertised address used while joining.",
            };
            Option<string[]> remoteAddresses = new("--remote-addr")
            {
                Description = "Remote manager address. Repeat for more than one.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            command.Arguments.Add(tokenArgument);
            command.Options.Add(tokenOption);
            command.Options.Add(listenAddress);
            command.Options.Add(advertiseAddress);
            command.Options.Add(remoteAddresses);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SwarmJoinAsync(
                        console,
                        host,
                        context,
                        parseResult.GetValue(tokenOption) ?? parseResult.GetValue(tokenArgument),
                        parseResult.GetValue(listenAddress),
                        parseResult.GetValue(advertiseAddress),
                        Values(parseResult, remoteAddresses),
                        cancellationToken));
            return command;
        }

        private static Command SwarmLeaveCommand()
        {
            Command command = new("leave", "Leave the active Swarm.");
            Option<bool> force = new("--force")
            {
                Description = "Leave even when this node is a manager.",
            };
            command.Options.Add(force);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SwarmLeaveAsync(
                        console,
                        host,
                        context,
                        parseResult.GetValue(force),
                        cancellationToken));
            return command;
        }

        private static Command SwarmUnlockCommand()
        {
            Command command = new("unlock", "Unlock an encrypted Swarm manager.");
            Argument<string?> keyArgument = new("unlock-key")
            {
                Description = "Swarm unlock key.",
                Arity = ArgumentArity.ZeroOrOne,
            };
            Option<string?> keyOption = new("--unlock-key")
            {
                Description = "Swarm unlock key.",
            };
            command.Arguments.Add(keyArgument);
            command.Options.Add(keyOption);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SwarmUnlockAsync(
                        console,
                        host,
                        context,
                        parseResult.GetValue(keyOption) ?? parseResult.GetValue(keyArgument),
                        cancellationToken));
            return command;
        }

        private static Command SwarmUnlockKeyCommand()
        {
            Command command = new("unlock-key", "Print the Swarm unlock key.");
            Handle(
                command,
                (_, console, host, context, cancellationToken) =>
                    SwarmUnlockKeyAsync(console, host, context, cancellationToken));
            return command;
        }

        private static Command SwarmUpdateCommand()
        {
            Command command = new("update", "Update the active Swarm.");
            Option<string?> name = new("--name")
            {
                Description = "Swarm name.",
            };
            Option<string[]> labels = LabelOption("Swarm label as NAME=VALUE.");
            command.Options.Add(name);
            command.Options.Add(labels);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SwarmUpdateAsync(
                        console,
                        host,
                        context,
                        parseResult.GetValue(name),
                        LabelsOrNull(parseResult, labels),
                        cancellationToken));
            return command;
        }

        private static Command SwarmInspectCommand()
        {
            Command command = new("inspect", "Print Swarm JSON.");
            Handle(
                command,
                (_, console, host, context, cancellationToken) =>
                    SwarmInspectAsync(console, host, context, cancellationToken));
            return command;
        }

        private static Command ServiceCommand()
        {
            Command command = new("service", "Manage Swarm services.");
            command.Subcommands.Add(ServiceCreateCommand());
            command.Subcommands.Add(ServiceInspectCommand());
            command.Subcommands.Add(ServiceLogsCommand());
            command.Subcommands.Add(ServiceListCommand());
            command.Subcommands.Add(ServicePsCommand());
            command.Subcommands.Add(ServiceRemoveCommand());
            command.Subcommands.Add(ServiceScaleCommand());
            command.Subcommands.Add(ServiceUpdateCommand());
            command.Subcommands.Add(ServiceRollbackCommand());
            return command;
        }

        private static Command ServiceCreateCommand()
        {
            Command command = new("create", "Create a Swarm service.");
            Argument<string> image = new("image")
            {
                Description = "Service image.",
            };
            Argument<string[]> commandArguments = new("command")
            {
                Description = "Optional container command and arguments.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            ServiceOptions options = ServiceOptions.Create();
            command.Arguments.Add(image);
            command.Arguments.Add(commandArguments);
            options.AddTo(command);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceCreateAsync(
                        console,
                        host,
                        context,
                        parseResult,
                        options,
                        parseResult.GetRequiredValue(image),
                        parseResult.GetValue(commandArguments) ?? [],
                        cancellationToken));
            return command;
        }

        private static Command ServiceInspectCommand()
        {
            Command command = new("inspect", "Print service JSON.");
            Argument<string> service = ServiceArgument();
            command.Arguments.Add(service);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceInspectAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(service),
                        cancellationToken));
            return command;
        }

        private static Command ServiceLogsCommand()
        {
            Command command = new("logs", "Stream service logs.");
            Argument<string> service = ServiceArgument();
            Option<bool> follow = new("--follow", "-f")
            {
                Description = "Follow log output.",
            };
            Option<int?> tail = new("--tail")
            {
                Description = "Number of lines to show from the end of the logs.",
            };
            Option<bool> timestamps = new("--timestamps", "-t")
            {
                Description = "Include timestamps in log output.",
            };
            Option<string?> since = new("--since")
            {
                Description = "Show logs after this Unix timestamp or date-time.",
            };
            Option<string?> until = new("--until")
            {
                Description = "Show logs before this Unix timestamp or date-time.",
            };
            command.Arguments.Add(service);
            command.Options.Add(follow);
            command.Options.Add(tail);
            command.Options.Add(timestamps);
            command.Options.Add(since);
            command.Options.Add(until);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceLogsAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(service),
                        parseResult.GetValue(follow),
                        parseResult.GetValue(tail),
                        parseResult.GetValue(timestamps),
                        parseResult.GetValue(since),
                        parseResult.GetValue(until),
                        cancellationToken));
            return command;
        }

        private static Command ServiceListCommand()
        {
            Command command = new("ls", "List Swarm services.");
            Option<string[]> filters = FilterOption();
            command.Options.Add(filters);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceListAsync(
                        console,
                        host,
                        context,
                        FiltersOrNull(parseResult, filters),
                        cancellationToken));
            return command;
        }

        private static Command ServicePsCommand()
        {
            Command command = new("ps", "List service tasks.");
            Argument<string> service = ServiceArgument();
            command.Arguments.Add(service);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServicePsAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(service),
                        cancellationToken));
            return command;
        }

        private static Command ServiceRemoveCommand()
        {
            Command command = new("rm", "Remove one or more services.");
            Argument<string[]> services = new("service")
            {
                Description = "Service name or ID. Repeat or pass multiple values.",
                Arity = ArgumentArity.OneOrMore,
            };
            command.Arguments.Add(services);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceRemoveAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(services),
                        cancellationToken));
            return command;
        }

        private static Command ServiceScaleCommand()
        {
            Command command = new("scale", "Scale a replicated service.");
            Argument<string> assignment = new("service=replicas")
            {
                Description = "Service name or ID and desired replica count.",
            };
            command.Arguments.Add(assignment);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceScaleAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(assignment),
                        cancellationToken));
            return command;
        }

        private static Command ServiceUpdateCommand()
        {
            Command command = new("update", "Update a Swarm service.");
            Argument<string> service = ServiceArgument();
            ServiceOptions options = ServiceOptions.Create();
            command.Arguments.Add(service);
            options.AddTo(command);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceUpdateAsync(
                        console,
                        host,
                        context,
                        parseResult,
                        options,
                        parseResult.GetRequiredValue(service),
                        cancellationToken));
            return command;
        }

        private static Command ServiceRollbackCommand()
        {
            Command command = new("rollback", "Roll back a Swarm service.");
            Argument<string> service = ServiceArgument();
            command.Arguments.Add(service);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ServiceRollbackAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(service),
                        cancellationToken));
            return command;
        }

        private static Command NodeCommand()
        {
            Command command = new("node", "Manage Swarm nodes.");
            command.Subcommands.Add(NodeListCommand());
            command.Subcommands.Add(NodeInspectCommand());
            command.Subcommands.Add(NodePsCommand());
            command.Subcommands.Add(NodeRemoveCommand());
            command.Subcommands.Add(NodeUpdateCommand());
            command.Subcommands.Add(NodePromoteCommand());
            command.Subcommands.Add(NodeDemoteCommand());
            return command;
        }

        private static Command NodeListCommand()
        {
            Command command = new("ls", "List Swarm nodes.");
            Handle(
                command,
                (_, console, host, context, cancellationToken) =>
                    NodeListAsync(console, host, context, cancellationToken));
            return command;
        }

        private static Command NodeInspectCommand()
        {
            Command command = new("inspect", "Print node JSON.");
            Argument<string> node = NodeArgument();
            command.Arguments.Add(node);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    NodeInspectAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(node),
                        cancellationToken));
            return command;
        }

        private static Command NodePsCommand()
        {
            Command command = new("ps", "List tasks assigned to a node.");
            Argument<string> node = NodeArgument();
            command.Arguments.Add(node);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    NodePsAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(node),
                        cancellationToken));
            return command;
        }

        private static Command NodeRemoveCommand()
        {
            Command command = new("rm", "Remove a Swarm node.");
            Argument<string> node = NodeArgument();
            Option<bool> force = new("--force")
            {
                Description = "Remove the node even when it is still a manager.",
            };
            command.Arguments.Add(node);
            command.Options.Add(force);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    NodeRemoveAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(node),
                        parseResult.GetValue(force),
                        cancellationToken));
            return command;
        }

        private static Command NodeUpdateCommand()
        {
            Command command = new("update", "Update a Swarm node.");
            Argument<string> node = NodeArgument();
            Option<string?> availability = new("--availability")
            {
                Description = "Node availability, such as active, drain, or pause.",
            };
            Option<string?> role = new("--role")
            {
                Description = "Node role, either manager or worker.",
            };
            Option<string[]> labels = LabelOption("Node label as NAME=VALUE.");
            command.Arguments.Add(node);
            command.Options.Add(availability);
            command.Options.Add(role);
            command.Options.Add(labels);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    NodeUpdateAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(node),
                        parseResult.GetValue(availability),
                        parseResult.GetValue(role),
                        LabelsOrNull(parseResult, labels),
                        cancellationToken));
            return command;
        }

        private static Command NodePromoteCommand()
        {
            Command command = new("promote", "Promote a node to manager.");
            Argument<string> node = NodeArgument();
            command.Arguments.Add(node);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    NodeRoleAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(node),
                        "manager",
                        cancellationToken));
            return command;
        }

        private static Command NodeDemoteCommand()
        {
            Command command = new("demote", "Demote a node to worker.");
            Argument<string> node = NodeArgument();
            command.Arguments.Add(node);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    NodeRoleAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(node),
                        "worker",
                        cancellationToken));
            return command;
        }

        private static Command SecretCommand()
        {
            Command command = new("secret", "Manage Swarm secrets.");
            command.Subcommands.Add(SecretCreateCommand());
            command.Subcommands.Add(SecretInspectCommand());
            command.Subcommands.Add(SecretListCommand());
            command.Subcommands.Add(SecretRemoveCommand());
            return command;
        }

        private static Command SecretCreateCommand()
        {
            Command command = new("create", "Create a Swarm secret.");
            Argument<string> name = ResourceArgument("secret", "Secret name.");
            Argument<string?> file = new("file")
            {
                Description = "File containing secret data.",
                Arity = ArgumentArity.ZeroOrOne,
            };
            Option<string[]> labels = LabelOption("Secret label as NAME=VALUE.");
            command.Arguments.Add(name);
            command.Arguments.Add(file);
            command.Options.Add(labels);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SecretCreateAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(name),
                        parseResult.GetValue(file),
                        LabelsOrNull(parseResult, labels),
                        cancellationToken));
            return command;
        }

        private static Command SecretInspectCommand()
        {
            Command command = new("inspect", "Print secret JSON.");
            Argument<string> secret = ResourceArgument("secret", "Secret name or ID.");
            command.Arguments.Add(secret);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SecretInspectAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(secret),
                        cancellationToken));
            return command;
        }

        private static Command SecretListCommand()
        {
            Command command = new("ls", "List Swarm secrets.");
            Option<string[]> filters = FilterOption();
            command.Options.Add(filters);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SecretListAsync(
                        console,
                        host,
                        context,
                        FiltersOrNull(parseResult, filters),
                        cancellationToken));
            return command;
        }

        private static Command SecretRemoveCommand()
        {
            Command command = new("rm", "Remove one or more secrets.");
            Argument<string[]> secrets = new("secret")
            {
                Description = "Secret name or ID. Pass multiple values to remove several.",
                Arity = ArgumentArity.OneOrMore,
            };
            command.Arguments.Add(secrets);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    SecretRemoveAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(secrets),
                        cancellationToken));
            return command;
        }

        private static Command ConfigCommand()
        {
            Command command = new("config", "Manage Swarm configs.");
            command.Subcommands.Add(ConfigCreateCommand());
            command.Subcommands.Add(ConfigInspectCommand());
            command.Subcommands.Add(ConfigListCommand());
            command.Subcommands.Add(ConfigRemoveCommand());
            return command;
        }

        private static Command ConfigCreateCommand()
        {
            Command command = new("create", "Create a Swarm config.");
            Argument<string> name = ResourceArgument("config", "Config name.");
            Argument<string?> file = new("file")
            {
                Description = "File containing config data.",
                Arity = ArgumentArity.ZeroOrOne,
            };
            Option<string[]> labels = LabelOption("Config label as NAME=VALUE.");
            command.Arguments.Add(name);
            command.Arguments.Add(file);
            command.Options.Add(labels);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ConfigCreateAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(name),
                        parseResult.GetValue(file),
                        LabelsOrNull(parseResult, labels),
                        cancellationToken));
            return command;
        }

        private static Command ConfigInspectCommand()
        {
            Command command = new("inspect", "Print config JSON.");
            Argument<string> config = ResourceArgument("config", "Config name or ID.");
            command.Arguments.Add(config);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ConfigInspectAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(config),
                        cancellationToken));
            return command;
        }

        private static Command ConfigListCommand()
        {
            Command command = new("ls", "List Swarm configs.");
            Option<string[]> filters = FilterOption();
            command.Options.Add(filters);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ConfigListAsync(
                        console,
                        host,
                        context,
                        FiltersOrNull(parseResult, filters),
                        cancellationToken));
            return command;
        }

        private static Command ConfigRemoveCommand()
        {
            Command command = new("rm", "Remove one or more configs.");
            Argument<string[]> configs = new("config")
            {
                Description = "Config name or ID. Pass multiple values to remove several.",
                Arity = ArgumentArity.OneOrMore,
            };
            command.Arguments.Add(configs);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    ConfigRemoveAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(configs),
                        cancellationToken));
            return command;
        }

        private static Command StackCommand()
        {
            Command command = new("stack", "Manage Compose Swarm stacks.");
            StackFlags stackFlags = StackFlags.Create();
            command.Subcommands.Add(StackConfigCommand(stackFlags));
            command.Subcommands.Add(StackDeployCommand(stackFlags));
            command.Subcommands.Add(StackListCommand());
            command.Subcommands.Add(StackPsCommand());
            command.Subcommands.Add(StackServicesCommand());
            command.Subcommands.Add(StackRemoveCommand());
            return command;
        }

        private static Command StackConfigCommand(StackFlags stackFlags)
        {
            Command command = new("config", "Render the resolved stack document.");
            Option<string> format = new("--format")
            {
                Description = "Output format: yaml or json.",
                DefaultValueFactory = _ => "yaml",
            };
            format.AcceptOnlyFromAmong("yaml", "json");
            stackFlags.AddTo(command);
            command.Options.Add(format);
            Handle(
                command,
                (parseResult, console, _, _, _) =>
                {
                    string text = RenderStackConfig(
                        stackFlags.Bind(parseResult),
                        parseResult.GetValue(format) ?? "yaml");
                    WriteText(console, text);
                    return Task.FromResult(0);
                });
            return command;
        }

        private static Command StackDeployCommand(StackFlags stackFlags)
        {
            Command command = new("deploy", "Deploy a Compose stack to Swarm.");
            Option<bool> prune = new("--prune")
            {
                Description = "Remove services in the stack that are not in the file.",
            };
            Option<bool> allowPublishedPorts = new("--allow-published-ports")
            {
                Description = "Allow services to publish ports outside the Swarm.",
            };
            stackFlags.AddTo(command);
            command.Options.Add(prune);
            command.Options.Add(allowPublishedPorts);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    StackDeployAsync(
                        console,
                        host,
                        context,
                        stackFlags.Bind(parseResult),
                        parseResult.GetValue(prune),
                        parseResult.GetValue(allowPublishedPorts),
                        cancellationToken));
            return command;
        }

        private static Command StackListCommand()
        {
            Command command = new("ls", "List Swarm stacks.");
            Handle(
                command,
                (_, console, host, context, cancellationToken) =>
                    StackListAsync(console, host, context, cancellationToken));
            return command;
        }

        private static Command StackPsCommand()
        {
            Command command = new("ps", "List tasks belonging to a stack.");
            Argument<string> stack = ResourceArgument("stack", "Stack name.");
            command.Arguments.Add(stack);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    StackPsAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(stack),
                        cancellationToken));
            return command;
        }

        private static Command StackServicesCommand()
        {
            Command command = new("services", "List services belonging to a stack.");
            Argument<string> stack = ResourceArgument("stack", "Stack name.");
            command.Arguments.Add(stack);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    StackServicesAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(stack),
                        cancellationToken));
            return command;
        }

        private static Command StackRemoveCommand()
        {
            Command command = new("rm", "Remove a Swarm stack and its labeled resources.");
            Argument<string> stack = ResourceArgument("stack", "Stack name.");
            command.Arguments.Add(stack);
            Handle(
                command,
                (parseResult, console, host, context, cancellationToken) =>
                    StackRemoveAsync(
                        console,
                        host,
                        context,
                        parseResult.GetRequiredValue(stack),
                        cancellationToken));
            return command;
        }

        private static async Task<int> SwarmInitAsync(
            CliConsole console,
            string? host,
            string? context,
            string? listenAddress,
            string? advertiseAddress,
            CancellationToken cancellationToken)
        {
            RequireValue(listenAddress, "A Swarm listen address is required.");
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    string id = await client.Swarm.InitializeAsync(
                        new SwarmInitializeParameters
                        {
                            ListenAddress = listenAddress!,
                            AdvertiseAddress = advertiseAddress,
                        },
                        token).ConfigureAwait(false);
                    console.WriteLine(id);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SwarmJoinAsync(
            CliConsole console,
            string? host,
            string? context,
            string? token,
            string? listenAddress,
            string? advertiseAddress,
            IReadOnlyList<string> remoteAddresses,
            CancellationToken cancellationToken)
        {
            RequireValue(token, "A Swarm join token is required.");
            RequireValues(remoteAddresses, "At least one remote manager address is required.");
            return await RunAsync(
                console,
                host,
                context,
                async (client, operationToken) =>
                {
                    await client.Swarm.JoinAsync(
                        new SwarmJoinParameters
                        {
                            JoinToken = token!,
                            ListenAddress = listenAddress,
                            AdvertiseAddress = advertiseAddress,
                            RemoteAddresses = remoteAddresses,
                        },
                        operationToken).ConfigureAwait(false);
                    console.WriteLine("This node joined the Swarm.");
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SwarmLeaveAsync(
            CliConsole console,
            string? host,
            string? context,
            bool force,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.Swarm.LeaveAsync(
                        new SwarmLeaveParameters { Force = force },
                        token).ConfigureAwait(false);
                    console.WriteLine("This node left the Swarm.");
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SwarmUnlockAsync(
            CliConsole console,
            string? host,
            string? context,
            string? key,
            CancellationToken cancellationToken)
        {
            RequireValue(key, "A Swarm unlock key is required.");
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.Swarm.UnlockAsync(
                        new SwarmUnlockParameters { UnlockKey = key! },
                        token).ConfigureAwait(false);
                    console.WriteLine("Swarm unlocked.");
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SwarmUnlockKeyAsync(
            CliConsole console,
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmUnlockResponse response = await client.Swarm
                        .GetUnlockKeyAsync(token)
                        .ConfigureAwait(false);
                    console.WriteLine(response.UnlockKey);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SwarmUpdateAsync(
            CliConsole console,
            string? host,
            string? context,
            string? name,
            IReadOnlyDictionary<string, string>? labels,
            CancellationToken cancellationToken)
        {
            if (name is not null)
                RequireValue(name, "A Swarm name cannot be empty.");

            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmInspectResponse current = await client.Swarm
                        .InspectAsync(token)
                        .ConfigureAwait(false);
                    long version = RequireVersion(
                        current.Version,
                        "Swarm",
                        current.Id);
                    SwarmUpdateParameters parameters = new()
                    {
                        Name = name ?? StringProperty(current.Specification, "Name"),
                        Labels = labels ?? LabelsFromSpecification(current.Specification),
                    };
                    await client.Swarm.UpdateAsync(
                        version,
                        parameters,
                        token).ConfigureAwait(false);
                    console.WriteLine("Swarm updated.");
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SwarmInspectAsync(
            CliConsole console,
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmInspectResponse response = await client.Swarm
                        .InspectAsync(token)
                        .ConfigureAwait(false);
                    WriteJson(console, response);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceCreateAsync(
            CliConsole console,
            string? host,
            string? context,
            ParseResult parseResult,
            ServiceOptions options,
            string image,
            string[] commandArguments,
            CancellationToken cancellationToken)
        {
            string? name = parseResult.GetValue(options.Name);
            RequireValue(name, "A service name is required. Use --name.");
            RequireValue(image, "A service image is required.");
            JsonElement? taskTemplate = JsonOption(
                parseResult.GetValue(options.TaskTemplate),
                "task-template");
            taskTemplate ??= CreateTaskTemplate(image, commandArguments);
            JsonElement? mode = JsonOption(
                parseResult.GetValue(options.Mode),
                "mode");
            if (parseResult.GetValue(options.Replicas) is int replicas)
            {
                ValidateReplicas(replicas);
                mode = ReplicaMode(mode, replicas);
            }

            SwarmServiceCreateParameters parameters = new()
            {
                Name = name!,
                Labels = LabelsOrNull(parseResult, options.Labels),
                TaskTemplate = taskTemplate,
                Mode = mode,
                EndpointSpec = JsonOption(
                    parseResult.GetValue(options.EndpointSpec),
                    "endpoint-spec"),
                Networks = JsonOption(
                    parseResult.GetValue(options.Networks),
                    "networks"),
                UpdateConfig = JsonOption(
                    parseResult.GetValue(options.UpdateConfig),
                    "update-config"),
            };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmServiceCreateResponse response = await client.Swarm
                        .CreateServiceAsync(parameters, token)
                        .ConfigureAwait(false);
                    console.WriteLine(response.Id);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceInspectAsync(
            CliConsole console,
            string? host,
            string? context,
            string service,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        service,
                        DockerInspectObjectType.Service,
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceLogsAsync(
            CliConsole console,
            string? host,
            string? context,
            string service,
            bool follow,
            int? tail,
            bool timestamps,
            string? since,
            string? until,
            CancellationToken cancellationToken)
        {
            ContainerLogsParameters parameters = new()
            {
                Follow = follow,
                StandardOutput = true,
                StandardError = true,
                Timestamps = timestamps,
                Tail = tail,
                Since = ParseLogTime(since, "since"),
                Until = ParseLogTime(until, "until"),
            };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await WriteLogsAsync(
                        client.Swarm.GetServiceLogsAsync(service, parameters, token),
                        console,
                        token).ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceListAsync(
            CliConsole console,
            string? host,
            string? context,
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters,
            CancellationToken cancellationToken)
        {
            SwarmServiceListParameters? parameters = filters is null
                ? null
                : new SwarmServiceListParameters { Filters = filters };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<SwarmServiceResponse> services = await client.Swarm
                        .ListServicesAsync(parameters, token)
                        .ConfigureAwait(false);
                    WriteServices(console, services);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServicePsAsync(
            CliConsole console,
            string? host,
            string? context,
            string service,
            CancellationToken cancellationToken)
        {
            TaskListParameters parameters = new()
            {
                Filters = new Dictionary<string, IReadOnlyList<string>>
                {
                    ["service"] = [service],
                },
            };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<TaskResponse> tasks = await client.Tasks
                        .ListTasksAsync(parameters, token)
                        .ConfigureAwait(false);
                    await WriteTasksAsync(client, console, tasks, token)
                        .ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceRemoveAsync(
            CliConsole console,
            string? host,
            string? context,
            string[] services,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await CliBatch.EachAsync(
                        console,
                        services,
                        (service, itemToken) => client.Swarm.RemoveServiceAsync(
                            service,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceScaleAsync(
            CliConsole console,
            string? host,
            string? context,
            string assignment,
            CancellationToken cancellationToken)
        {
            (string service, int replicas) = ParseScale(assignment);
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmServiceResponse currentResponse = await client.Swarm
                        .InspectServiceAsync(service, token)
                        .ConfigureAwait(false);
                    SwarmServiceCreateParameters current = ReadServiceParameters(
                        currentResponse);
                    long version = RequireVersion(
                        currentResponse.Version,
                        "service",
                        service);
                    SwarmServiceCreateParameters desired = CopyServiceParameters(
                        current,
                        ReplicaMode(current.Mode, replicas));
                    SwarmServiceUpdateResponse update = await client.Swarm
                        .UpdateServiceAsync(service, version, desired, token)
                        .ConfigureAwait(false);
                    foreach (string warning in update.Warnings)
                        console.Warning(warning);
                    console.WriteLine(service);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceUpdateAsync(
            CliConsole console,
            string? host,
            string? context,
            ParseResult parseResult,
            ServiceOptions options,
            string service,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmServiceResponse response = await client.Swarm
                        .InspectServiceAsync(service, token)
                        .ConfigureAwait(false);
                    SwarmServiceCreateParameters current = ReadServiceParameters(response);
                    long version = RequireVersion(response.Version, "service", service);
                    string? name = parseResult.GetValue(options.Name);
                    if (name is not null)
                        RequireValue(name, "A service name cannot be empty.");

                    JsonElement? mode = JsonOption(
                        parseResult.GetValue(options.Mode),
                        "mode") ?? current.Mode;
                    if (parseResult.GetValue(options.Replicas) is int replicas)
                    {
                        ValidateReplicas(replicas);
                        mode = ReplicaMode(mode, replicas);
                    }

                    SwarmServiceCreateParameters desired = new()
                    {
                        Name = name ?? current.Name,
                        Labels = LabelsOrNull(parseResult, options.Labels) ?? current.Labels,
                        TaskTemplate = JsonOption(
                            parseResult.GetValue(options.TaskTemplate),
                            "task-template") ?? current.TaskTemplate,
                        Mode = mode,
                        EndpointSpec = JsonOption(
                            parseResult.GetValue(options.EndpointSpec),
                            "endpoint-spec") ?? current.EndpointSpec,
                        Networks = JsonOption(
                            parseResult.GetValue(options.Networks),
                            "networks") ?? current.Networks,
                        UpdateConfig = JsonOption(
                            parseResult.GetValue(options.UpdateConfig),
                            "update-config") ?? current.UpdateConfig,
                        RollbackConfig = current.RollbackConfig,
                    };
                    SwarmServiceUpdateResponse update = await client.Swarm
                        .UpdateServiceAsync(service, version, desired, token)
                        .ConfigureAwait(false);
                    foreach (string warning in update.Warnings)
                        console.Warning(warning);
                    console.WriteLine(service);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ServiceRollbackAsync(
            CliConsole console,
            string? host,
            string? context,
            string service,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmServiceResponse response = await client.Swarm
                        .InspectServiceAsync(service, token)
                        .ConfigureAwait(false);
                    SwarmServiceCreateParameters current = ReadServiceParameters(
                        response);
                    long version = RequireVersion(
                        response.Version,
                        "service",
                        service);
                    SwarmServiceUpdateResponse update = await client.Swarm
                        .RollbackServiceAsync(service, version, current, token)
                        .ConfigureAwait(false);
                    foreach (string warning in update.Warnings)
                        console.Warning(warning);

                    console.WriteLine($"service rolled back: {current.Name}");
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> NodeListAsync(
            CliConsole console,
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<SwarmNodeResponse> nodes = await client.Swarm
                        .ListNodesAsync(token)
                        .ConfigureAwait(false);
                    WriteNodes(console, nodes);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> NodeInspectAsync(
            CliConsole console,
            string? host,
            string? context,
            string node,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        node,
                        DockerInspectObjectType.Node,
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> NodePsAsync(
            CliConsole console,
            string? host,
            string? context,
            string node,
            CancellationToken cancellationToken)
        {
            TaskListParameters parameters = new()
            {
                Filters = new Dictionary<string, IReadOnlyList<string>>
                {
                    ["node"] = [node],
                },
            };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<TaskResponse> tasks = await client.Tasks
                        .ListTasksAsync(parameters, token)
                        .ConfigureAwait(false);
                    await WriteTasksAsync(client, console, tasks, token)
                        .ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> NodeRemoveAsync(
            CliConsole console,
            string? host,
            string? context,
            string node,
            bool force,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.Swarm.RemoveNodeAsync(node, force, token)
                        .ConfigureAwait(false);
                    console.WriteLine(node);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> NodeUpdateAsync(
            CliConsole console,
            string? host,
            string? context,
            string node,
            string? availability,
            string? role,
            IReadOnlyDictionary<string, string>? labels,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmNodeResponse current = await client.Swarm
                        .InspectNodeAsync(node, token)
                        .ConfigureAwait(false);
                    long version = RequireVersion(current.Version, "node", node);
                    SwarmNodeUpdateParameters currentParameters = ReadNodeParameters(
                        current,
                        node);
                    await client.Swarm.UpdateNodeAsync(
                        node,
                        version,
                        new SwarmNodeUpdateParameters
                        {
                            Availability = availability ?? currentParameters.Availability,
                            Role = role ?? currentParameters.Role,
                            Labels = labels ?? currentParameters.Labels,
                        },
                        token).ConfigureAwait(false);
                    console.WriteLine(node);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> NodeRoleAsync(
            CliConsole console,
            string? host,
            string? context,
            string node,
            string role,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SwarmNodeResponse current = await client.Swarm
                        .InspectNodeAsync(node, token)
                        .ConfigureAwait(false);
                    long version = RequireVersion(current.Version, "node", node);
                    SwarmNodeUpdateParameters currentParameters = ReadNodeParameters(
                        current,
                        node);
                    await client.Swarm.UpdateNodeAsync(
                        node,
                        version,
                        new SwarmNodeUpdateParameters
                        {
                            Availability = currentParameters.Availability,
                            Role = role,
                            Labels = currentParameters.Labels,
                        },
                        token).ConfigureAwait(false);
                    console.WriteLine(node);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SecretCreateAsync(
            CliConsole console,
            string? host,
            string? context,
            string name,
            string? file,
            IReadOnlyDictionary<string, string>? labels,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    SecretCreateResponse response = await client.Secrets
                        .CreateSecretAsync(
                            new SecretCreateParameters
                            {
                                Name = name,
                                Labels = labels,
                                Data = await ReadDataAsync(file, token).ConfigureAwait(false),
                            },
                            token)
                        .ConfigureAwait(false);
                    console.WriteLine(response.Id);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SecretInspectAsync(
            CliConsole console,
            string? host,
            string? context,
            string secret,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        secret,
                        DockerInspectObjectType.Secret,
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SecretListAsync(
            CliConsole console,
            string? host,
            string? context,
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters,
            CancellationToken cancellationToken)
        {
            SecretListParameters? parameters = filters is null
                ? null
                : new SecretListParameters { Filters = filters };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<SecretResponse> secrets = await client.Secrets
                        .ListSecretsAsync(parameters, token)
                        .ConfigureAwait(false);
                    WriteSecrets(console, secrets);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> SecretRemoveAsync(
            CliConsole console,
            string? host,
            string? context,
            string[] secrets,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await CliBatch.EachAsync(
                        console,
                        secrets,
                        (secret, itemToken) => client.Secrets.RemoveSecretAsync(
                            secret,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ConfigCreateAsync(
            CliConsole console,
            string? host,
            string? context,
            string name,
            string? file,
            IReadOnlyDictionary<string, string>? labels,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ConfigCreateResponse response = await client.Configs
                        .CreateConfigAsync(
                            new ConfigCreateParameters
                            {
                                Name = name,
                                Labels = labels,
                                Data = await ReadDataAsync(file, token).ConfigureAwait(false),
                            },
                            token)
                        .ConfigureAwait(false);
                    console.WriteLine(response.Id);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ConfigInspectAsync(
            CliConsole console,
            string? host,
            string? context,
            string config,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        config,
                        DockerInspectObjectType.Config,
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ConfigListAsync(
            CliConsole console,
            string? host,
            string? context,
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters,
            CancellationToken cancellationToken)
        {
            ConfigListParameters? parameters = filters is null
                ? null
                : new ConfigListParameters { Filters = filters };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<ConfigResponse> configs = await client.Configs
                        .ListConfigsAsync(parameters, token)
                        .ConfigureAwait(false);
                    WriteConfigs(console, configs);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ConfigRemoveAsync(
            CliConsole console,
            string? host,
            string? context,
            string[] configs,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await CliBatch.EachAsync(
                        console,
                        configs,
                        (config, itemToken) => client.Configs.RemoveConfigAsync(
                            config,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static string RenderStackConfig(ComposeRequest request, string format)
        {
            ComposeAppBuilder builder = ComposeSessions.CreateBuilder(request);
            return string.Equals(format, "json", StringComparison.Ordinal)
                ? builder.BuildStackJson()
                : builder.BuildStackYaml();
        }

        private static async Task<int> StackDeployAsync(
            CliConsole console,
            string? host,
            string? context,
            ComposeRequest request,
            bool prune,
            bool allowPublishedPorts,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    DockerComposeCapabilityProbe probe = new(client);
                    ComposeDockerCapabilities capabilities = await probe
                        .ProbeAsync(token)
                        .ConfigureAwait(false);
                    ComposeSwarmExecutionOptions options = new()
                    {
                        Enabled = true,
                        AllowPublishedPorts = allowPublishedPorts,
                        MaterializationPolicy = new ComposeMaterializationPolicy
                        {
                            Environment = request.Environment,
                        },
                    };
                    ComposeStackApp application = ComposeSessions
                        .CreateBuilder(request)
                        .BuildStack(
                            new DockerClientComposeSwarmEngine(client),
                            capabilities,
                            options);
                    IReadOnlyList<ComposeSwarmServiceResult> services = await application
                        .DeployAsync(prune, token)
                        .ConfigureAwait(false);
                    foreach (ComposeSwarmServiceResult service in services)
                    {
                        string name = string.IsNullOrWhiteSpace(service.ResourceName)
                            ? service.Service
                            : service.ResourceName;
                        console.WriteLine(
                            service.Created
                                ? "Creating service " + name
                                : "Updating service " + name);
                    }

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> StackListAsync(
            CliConsole console,
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<SwarmServiceResponse> services = await client.Swarm
                        .ListServicesAsync(cancellationToken: token)
                        .ConfigureAwait(false);
                    WriteStacks(console, services);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> StackPsAsync(
            CliConsole console,
            string? host,
            string? context,
            string stack,
            CancellationToken cancellationToken)
        {
            TaskListParameters parameters = StackTaskParameters(stack);
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<TaskResponse> tasks = await client.Tasks
                        .ListTasksAsync(parameters, token)
                        .ConfigureAwait(false);
                    await WriteTasksAsync(client, console, tasks, token)
                        .ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> StackServicesAsync(
            CliConsole console,
            string? host,
            string? context,
            string stack,
            CancellationToken cancellationToken)
        {
            SwarmServiceListParameters parameters = StackServiceParameters(stack);
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<SwarmServiceResponse> services = await client.Swarm
                        .ListServicesAsync(parameters, token)
                        .ConfigureAwait(false);
                    WriteServices(console, services);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> StackRemoveAsync(
            CliConsole console,
            string? host,
            string? context,
            string stack,
            CancellationToken cancellationToken)
        {
            SwarmServiceListParameters serviceParameters = StackServiceParameters(stack);
            ConfigListParameters configParameters = StackConfigParameters(stack);
            SecretListParameters secretParameters = StackSecretParameters(stack);
            NetworkListParameters networkParameters = StackNetworkParameters(stack);
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<SwarmServiceResponse> services = await client.Swarm
                        .ListServicesAsync(serviceParameters, token)
                        .ConfigureAwait(false);
                    foreach (SwarmServiceResponse service in services)
                    {
                        await client.Swarm.RemoveServiceAsync(service.Id, token)
                            .ConfigureAwait(false);
                        console.WriteLine(ServiceName(service));
                    }

                    IList<ConfigResponse> configs = await client.Configs
                        .ListConfigsAsync(configParameters, token)
                        .ConfigureAwait(false);
                    foreach (ConfigResponse config in configs)
                    {
                        await client.Configs.RemoveConfigAsync(config.Id, token)
                            .ConfigureAwait(false);
                        console.WriteLine(config.Specification?.Name ?? config.Id);
                    }

                    IList<SecretResponse> secrets = await client.Secrets
                        .ListSecretsAsync(secretParameters, token)
                        .ConfigureAwait(false);
                    foreach (SecretResponse secret in secrets)
                    {
                        await client.Secrets.RemoveSecretAsync(secret.Id, token)
                            .ConfigureAwait(false);
                        console.WriteLine(secret.Specification?.Name ?? secret.Id);
                    }

                    IList<NetworkResponse> networks = await client.Networks
                        .ListNetworksAsync(networkParameters, token)
                        .ConfigureAwait(false);
                    foreach (NetworkResponse network in networks)
                    {
                        await client.Networks.RemoveNetworkAsync(network.Id, token)
                            .ConfigureAwait(false);
                        console.WriteLine(network.Name);
                    }

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task WriteLogsAsync(
            IAsyncEnumerable<ContainerLogFrame> frames,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            await foreach (ContainerLogFrame frame in frames
                .WithCancellation(cancellationToken)
                .ConfigureAwait(false))
            {
                console.Out.Write(Encoding.UTF8.GetString(frame.Payload.Span));
            }
        }

        private static async Task<byte[]?> ReadDataAsync(
            string? file,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(file))
                return null;

            return await File.ReadAllBytesAsync(file, cancellationToken)
                .ConfigureAwait(false);
        }

        private static async Task<int> RunAsync(
            CliConsole console,
            string? host,
            string? context,
            Func<DockerClient, CancellationToken, Task<int>> action,
            CancellationToken cancellationToken)
        {
            using DockerClient client = DockerClients.Create(host, context);
            return await action(client, cancellationToken).ConfigureAwait(false);
        }

        private static void Handle(
            Command command,
            Func<ParseResult, CliConsole, string?, string?, CancellationToken, Task<int>> action)
        {
            Option<string?> host = CreateHostOption();
            Option<string?> context = CreateContextOption();
            command.Options.Add(host);
            command.Options.Add(context);
            command.SetAction(
                async (ParseResult parseResult, CancellationToken cancellationToken) =>
                {
                    CliInvocation.Apply(parseResult);
                    CliConsole console = ConsoleFor(parseResult);
                    try
                    {
                        return await action(
                            parseResult,
                            console,
                            parseResult.GetValue(host),
                            parseResult.GetValue(context),
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        WriteError(console, exception);
                        return 1;
                    }
                });
        }

        private static CliConsole ConsoleFor(ParseResult parseResult)
        {
            InvocationConfiguration configuration = parseResult.InvocationConfiguration;
            return CliConsole.Create(configuration.Output, configuration.Error);
        }

        private static Option<string?> CreateHostOption()
        {
            return new Option<string?>("--host", "-H")
            {
                Description = "Daemon socket to connect to.",
            };
        }

        private static Option<string?> CreateContextOption()
        {
            return new Option<string?>("--context")
            {
                Description = "Docker context name.",
            };
        }

        private static Option<string[]> FilterOption()
        {
            return new Option<string[]>("--filter")
            {
                Description = "Engine filter as NAME=VALUE. Repeat for more filters.",
                Arity = ArgumentArity.ZeroOrMore,
            };
        }

        private static Option<string[]> LabelOption(string description)
        {
            return new Option<string[]>("--label", "-l")
            {
                Description = description,
                Arity = ArgumentArity.ZeroOrMore,
            };
        }

        private static Argument<string> ServiceArgument()
        {
            return new Argument<string>("service")
            {
                Description = "Service name or ID.",
            };
        }

        private static Argument<string> NodeArgument()
        {
            return new Argument<string>("node")
            {
                Description = "Node name or ID.",
            };
        }

        private static Argument<string> ResourceArgument(
            string name,
            string description)
        {
            return new Argument<string>(name)
            {
                Description = description,
            };
        }

        private static IReadOnlyList<string> Values(
            ParseResult parseResult,
            Option<string[]> option)
        {
            return parseResult.GetValue(option) ?? [];
        }

        private static IReadOnlyDictionary<string, string>? LabelsOrNull(
            ParseResult parseResult,
            Option<string[]> option)
        {
            string[]? values = parseResult.GetValue(option);
            return values is null ? null : ParseLabels(values);
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>>? FiltersOrNull(
            ParseResult parseResult,
            Option<string[]> option)
        {
            string[]? values = parseResult.GetValue(option);
            return values is null ? null : ParseFilters(values);
        }

        private static IReadOnlyDictionary<string, string> ParseLabels(
            IEnumerable<string> values)
        {
            Dictionary<string, string> labels = new(StringComparer.Ordinal);
            foreach (string value in values)
            {
                int split = value.IndexOf('=', StringComparison.Ordinal);
                if (split == 0)
                {
                    throw new DockerConfigurationException(
                        $"A label must have a name: '{value}'.");
                }

                string name = split < 0 ? value : value[..split];
                string label = split < 0 ? string.Empty : value[(split + 1)..];
                labels[name] = label;
            }

            return labels;
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> ParseFilters(
            IEnumerable<string> values)
        {
            Dictionary<string, List<string>> filters = new(StringComparer.OrdinalIgnoreCase);
            foreach (string value in values)
            {
                (string name, string filter) = SplitPair(value, "filter");
                if (!filters.TryGetValue(name, out List<string>? items))
                {
                    items = [];
                    filters[name] = items;
                }

                items.Add(filter);
            }

            return filters.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<string>)pair.Value,
                StringComparer.OrdinalIgnoreCase);
        }

        private static (string name, string value) SplitPair(
            string value,
            string kind)
        {
            int split = value.IndexOf('=', StringComparison.Ordinal);
            if (split <= 0)
            {
                throw new DockerConfigurationException(
                    $"A {kind} must use NAME=VALUE: '{value}'.");
            }

            return (value[..split], value[(split + 1)..]);
        }

        private static JsonElement? JsonOption(string? value, string name)
        {
            if (value is null)
                return null;

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new DockerConfigurationException(
                    $"The --{name} value cannot be empty.");
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(value);
                return document.RootElement.Clone();
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    $"The --{name} value is not valid JSON: {exception.Message}");
            }
        }

        private static DateTimeOffset? ParseLogTime(string? value, string name)
        {
            if (value is null)
                return null;

            if (long.TryParse(
                    value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out long seconds))
            {
                return DateTimeOffset.FromUnixTimeSeconds(seconds);
            }

            if (DateTimeOffset.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTimeOffset result))
            {
                return result;
            }

            throw new DockerConfigurationException(
                $"The --{name} value must be a Unix timestamp or date-time.");
        }

        private static JsonElement CreateTaskTemplate(
            string image,
            string[] commandArguments)
        {
            JsonObject container = new()
            {
                ["Image"] = image,
            };
            if (commandArguments.Length > 0)
            {
                JsonArray command = new();
                foreach (string argument in commandArguments)
                    command.Add(argument);
                container["Command"] = command;
            }

            return JsonSerializer.SerializeToElement(
                new JsonObject
                {
                    ["ContainerSpec"] = container,
                });
        }

        private static JsonElement ReplicaMode(JsonElement? mode, int replicas)
        {
            ValidateReplicas(replicas);
            JsonObject root;
            if (mode is null || mode.Value.ValueKind == JsonValueKind.Undefined)
            {
                root = new JsonObject();
            }
            else if (mode.Value.ValueKind == JsonValueKind.Object)
            {
                root = JsonNode.Parse(mode.Value.GetRawText())?.AsObject()
                    ?? new JsonObject();
            }
            else
            {
                throw new DockerConfigurationException(
                    "A service mode must be a JSON object.");
            }

            if (root.ContainsKey("Global") && !root.ContainsKey("Replicated"))
            {
                throw new DockerConfigurationException(
                    "A global service cannot be scaled.");
            }

            if (root["Replicated"] is JsonObject replicated)
            {
                replicated["Replicas"] = replicas;
            }
            else
            {
                JsonObject created = new()
                {
                    ["Replicas"] = replicas,
                };
                root["Replicated"] = created;
            }

            return JsonSerializer.SerializeToElement(root);
        }

        private static void ValidateReplicas(int replicas)
        {
            if (replicas < 0)
            {
                throw new DockerConfigurationException(
                    "Replica count cannot be negative.");
            }
        }

        private static (string service, int replicas) ParseScale(string assignment)
        {
            int split = assignment.IndexOf('=', StringComparison.Ordinal);
            if (split <= 0 || split == assignment.Length - 1)
            {
                throw new DockerConfigurationException(
                    "A scale assignment must use SERVICE=REPLICAS.");
            }

            string service = assignment[..split];
            string value = assignment[(split + 1)..];
            if (!int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int replicas))
            {
                throw new DockerConfigurationException(
                    $"'{value}' is not a valid replica count.");
            }

            ValidateReplicas(replicas);
            return (service, replicas);
        }

        private static SwarmServiceCreateParameters ReadServiceParameters(
            SwarmServiceResponse response)
        {
            if (response.Specification.ValueKind != JsonValueKind.Object)
            {
                throw new DockerConfigurationException(
                    "The service response did not contain a service specification.");
            }

            try
            {
                SwarmServiceCreateParameters? parameters =
                    JsonSerializer.Deserialize<SwarmServiceCreateParameters>(
                        response.Specification.GetRawText());
                if (parameters is null)
                {
                    throw new DockerConfigurationException(
                        "The service response contained an empty specification.");
                }

                RequireValue(
                    parameters.Name,
                    $"The service '{response.Id}' has no name in its specification.");
                return parameters;
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    $"The service specification is invalid JSON: {exception.Message}");
            }
        }

        private static SwarmNodeUpdateParameters ReadNodeParameters(
            SwarmNodeResponse response,
            string node)
        {
            if (response.Specification.ValueKind != JsonValueKind.Object)
            {
                return new SwarmNodeUpdateParameters();
            }

            try
            {
                return JsonSerializer.Deserialize<SwarmNodeUpdateParameters>(
                        response.Specification.GetRawText())
                    ?? new SwarmNodeUpdateParameters();
            }
            catch (JsonException exception)
            {
                throw new DockerConfigurationException(
                    $"The node '{node}' specification is invalid JSON: "
                    + exception.Message);
            }
        }

        private static SwarmServiceCreateParameters CopyServiceParameters(
            SwarmServiceCreateParameters parameters,
            JsonElement? mode = null)
        {
            return new SwarmServiceCreateParameters
            {
                Name = parameters.Name,
                Labels = parameters.Labels,
                TaskTemplate = parameters.TaskTemplate,
                Mode = mode ?? parameters.Mode,
                EndpointSpec = parameters.EndpointSpec,
                Networks = parameters.Networks,
                UpdateConfig = parameters.UpdateConfig,
                RollbackConfig = parameters.RollbackConfig,
            };
        }

        private static long RequireVersion(
            DockerResourceVersion? version,
            string kind,
            string id)
        {
            return version?.Index
                ?? throw new DockerConfigurationException(
                    $"The {kind} '{id}' has no resource version.");
        }

        private static string? StringProperty(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(name, out JsonElement value))
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static IReadOnlyDictionary<string, string>? LabelsFromSpecification(
            JsonElement specification)
        {
            if (specification.ValueKind != JsonValueKind.Object
                || !specification.TryGetProperty(
                    "Labels",
                    out JsonElement labels)
                || labels.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            Dictionary<string, string> result = new(StringComparer.Ordinal);
            foreach (JsonProperty property in labels.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                    result[property.Name] = property.Value.GetString()!;
            }

            return result;
        }

        private static string? StackName(SwarmServiceResponse service)
        {
            if (service.Specification.ValueKind != JsonValueKind.Object
                || !service.Specification.TryGetProperty(
                    "Labels",
                    out JsonElement labels)
                || labels.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return StringProperty(labels, StackNamespaceLabel);
        }

        private static SwarmServiceListParameters StackServiceParameters(string stack)
        {
            return new SwarmServiceListParameters
            {
                Filters = new Dictionary<string, IReadOnlyList<string>>
                {
                    ["label"] = [$"{StackNamespaceLabel}={stack}"],
                },
            };
        }

        private static ConfigListParameters StackConfigParameters(string stack)
        {
            return new ConfigListParameters
            {
                Filters = StackFilters(stack),
            };
        }

        private static SecretListParameters StackSecretParameters(string stack)
        {
            return new SecretListParameters
            {
                Filters = StackFilters(stack),
            };
        }

        private static NetworkListParameters StackNetworkParameters(string stack)
        {
            return new NetworkListParameters
            {
                Filters = StackFilters(stack),
            };
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> StackFilters(
            string stack)
        {
            return new Dictionary<string, IReadOnlyList<string>>
            {
                ["label"] = [$"{StackNamespaceLabel}={stack}"],
            };
        }

        private static TaskListParameters StackTaskParameters(string stack)
        {
            return new TaskListParameters
            {
                Filters = new Dictionary<string, IReadOnlyList<string>>
                {
                    ["label"] = [$"{StackNamespaceLabel}={stack}"],
                },
            };
        }

        private static string ServiceName(SwarmServiceResponse service)
        {
            return StringProperty(service.Specification, "Name") ?? ShortId(service.Id);
        }

        private static string ServiceImage(SwarmServiceResponse service)
        {
            if (service.Specification.ValueKind != JsonValueKind.Object
                || !service.Specification.TryGetProperty(
                    "TaskTemplate",
                    out JsonElement taskTemplate)
                || taskTemplate.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            if (!taskTemplate.TryGetProperty(
                    "ContainerSpec",
                    out JsonElement containerSpec)
                || containerSpec.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            return StringProperty(containerSpec, "Image") ?? string.Empty;
        }

        private static string ServiceReplicas(SwarmServiceResponse service)
        {
            if (service.Specification.ValueKind != JsonValueKind.Object
                || !service.Specification.TryGetProperty(
                    "Mode",
                    out JsonElement mode)
                || mode.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            if (mode.TryGetProperty("Global", out _)
                || mode.TryGetProperty("GlobalJob", out _))
                return "global";

            if (!mode.TryGetProperty("Replicated", out JsonElement replicated)
                && !mode.TryGetProperty("ReplicatedJob", out replicated))
                return string.Empty;

            long desired = replicated.ValueKind == JsonValueKind.Object
                ? LongProperty(replicated, "Replicas")
                : 0;
            long running = 0;
            if (service.ServiceStatus is JsonElement status
                && status.ValueKind == JsonValueKind.Object)
            {
                running = LongProperty(status, "RunningTasks");
                if (status.TryGetProperty("DesiredTasks", out _))
                    desired = LongProperty(status, "DesiredTasks");
            }

            return running.ToString(CultureInfo.InvariantCulture)
                + "/"
                + desired.ToString(CultureInfo.InvariantCulture);
        }

        private static string ServicePorts(SwarmServiceResponse service)
        {
            if (service.Endpoint is not JsonElement endpoint
                || endpoint.ValueKind != JsonValueKind.Object
                || !endpoint.TryGetProperty("Ports", out JsonElement ports)
                || ports.ValueKind != JsonValueKind.Array)
            {
                return string.Empty;
            }

            List<string> values = [];
            foreach (JsonElement port in ports.EnumerateArray())
            {
                if (port.ValueKind != JsonValueKind.Object)
                    continue;

                string protocol = StringProperty(port, "Protocol") ?? "tcp";
                long target = LongProperty(port, "TargetPort");
                long published = LongProperty(port, "PublishedPort");
                string targetText = target.ToString(CultureInfo.InvariantCulture);
                if (published > 0)
                {
                    values.Add(
                        "*:"
                        + published.ToString(CultureInfo.InvariantCulture)
                        + "->"
                        + targetText
                        + "/"
                        + protocol);
                    continue;
                }

                values.Add(targetText + "/" + protocol);
            }

            return string.Join(", ", values);
        }

        private static long LongProperty(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out JsonElement value)
                || value.ValueKind != JsonValueKind.Number
                || !value.TryGetInt64(out long number))
            {
                return 0;
            }

            return number;
        }

        private static string TaskImage(TaskResponse task)
        {
            if (task.Specification is not JsonElement specification
                || specification.ValueKind != JsonValueKind.Object
                || !specification.TryGetProperty(
                    "ContainerSpec",
                    out JsonElement container)
                || container.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            return StringProperty(container, "Image") ?? string.Empty;
        }

        private static string TaskCurrentState(TaskResponse task, DateTimeOffset now)
        {
            string state = task.Status?.State ?? string.Empty;
            if (task.Status?.Timestamp is not DateTimeOffset timestamp)
                return state;

            return state
                + " "
                + DockerCliText.Ago(timestamp.ToUnixTimeSeconds(), now);
        }

        private static async Task<int> WriteDaemonInspectAsync(
            DockerClient client,
            CliConsole console,
            string id,
            DockerInspectObjectType objectType,
            CancellationToken cancellationToken)
        {
            DockerInspectResponse response = await client.Inspect
                .InspectAsync(id, objectType, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            await DockerCliText.WriteRawInspectAsync(console, response.Value, cancellationToken)
                .ConfigureAwait(false);
            return 0;
        }

        private static string ServiceMode(SwarmServiceResponse service)
        {
            if (service.Specification.ValueKind != JsonValueKind.Object
                || !service.Specification.TryGetProperty(
                    "Mode",
                    out JsonElement mode)
                || mode.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            if (mode.TryGetProperty("Replicated", out _))
                return "replicated";

            if (mode.TryGetProperty("Global", out _))
                return "global";

            if (mode.TryGetProperty("ReplicatedJob", out _))
                return "replicated-job";

            if (mode.TryGetProperty("GlobalJob", out _))
                return "global-job";

            return string.Empty;
        }

        private static string NodeManagerStatus(SwarmNodeResponse node)
        {
            if (node.ManagerStatus.ValueKind != JsonValueKind.Object)
                return string.Empty;

            if (node.ManagerStatus.TryGetProperty("Leader", out JsonElement leader)
                && leader.ValueKind == JsonValueKind.True)
                return "Leader";

            return StringProperty(node.ManagerStatus, "Reachability")
                ?? string.Empty;
        }

        private static string NodeEngineVersion(SwarmNodeResponse node)
        {
            if (node.Description.ValueKind != JsonValueKind.Object
                || !node.Description.TryGetProperty(
                    "Engine",
                    out JsonElement engine)
                || engine.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            return StringProperty(engine, "EngineVersion")
                ?? StringProperty(engine, "Version")
                ?? string.Empty;
        }

        private static string Ago(DateTimeOffset? timestamp)
        {
            if (timestamp is null)
                return string.Empty;

            return DockerCliText.Ago(
                timestamp.Value.ToUnixTimeSeconds(),
                DateTimeOffset.UtcNow);
        }

#pragma warning disable SA1202 // Table writers stay with the other formatters.
        /// <summary>
        /// Writes the <c>docker stack ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="services">
        /// The swarm's services. A stack is derived from the services carrying that
        /// stack's namespace label, because the Engine API has no stack object of
        /// its own.
        /// </param>
        internal static void WriteStacks(
            CliConsole console,
            IEnumerable<SwarmServiceResponse> services)
        {
            Dictionary<string, int> counts = new(StringComparer.Ordinal);
            foreach (SwarmServiceResponse service in services)
            {
                string? name = StackName(service);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                counts.TryGetValue(name, out int count);
                counts[name] = count + 1;
            }

            List<string[]> rows = counts
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new[]
                {
                    pair.Key,
                    pair.Value.ToString(CultureInfo.InvariantCulture),
                })
                .ToList();
            DockerCliText.WriteTable(console, ["NAME", "SERVICES"], rows);
        }

        /// <summary>
        /// Writes the <c>docker service ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="services">The swarm's services.</param>
        internal static void WriteServices(
            CliConsole console,
            IEnumerable<SwarmServiceResponse> services)
        {
            List<string[]> rows = [];
            foreach (SwarmServiceResponse service in services)
            {
                rows.Add(
                [
                    ShortId(service.Id),
                    ServiceName(service),
                    ServiceMode(service),
                    ServiceReplicas(service),
                    ServiceImage(service),
                    ServicePorts(service),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["ID", "NAME", "MODE", "REPLICAS", "IMAGE", "PORTS"],
                rows);
        }

        /// <summary>
        /// Writes the <c>docker node ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="nodes">The swarm's nodes.</param>
        internal static void WriteNodes(
            CliConsole console,
            IEnumerable<SwarmNodeResponse> nodes)
        {
            List<string[]> rows = [];
            foreach (SwarmNodeResponse node in nodes)
            {
                rows.Add(
                [
                    ShortId(node.Id),
                    StringProperty(node.Specification, "Hostname")
                        ?? ShortId(node.Id),
                    StringProperty(node.Status, "State") ?? string.Empty,
                    StringProperty(node.Specification, "Availability")
                        ?? string.Empty,
                    NodeManagerStatus(node),
                    NodeEngineVersion(node),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                [
                    "ID",
                    "HOSTNAME",
                    "STATUS",
                    "AVAILABILITY",
                    "MANAGER STATUS",
                    "ENGINE VERSION",
                ],
                rows);
        }

        private static async Task WriteTasksAsync(
            DockerClient client,
            CliConsole console,
            IEnumerable<TaskResponse> tasks,
            CancellationToken cancellationToken)
        {
            IList<SwarmServiceResponse> services = await client.Swarm
                .ListServicesAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            IList<SwarmNodeResponse> nodes = await client.Swarm
                .ListNodesAsync(cancellationToken)
                .ConfigureAwait(false);
            WriteTasks(console, tasks, services, nodes);
        }

        /// <summary>
        /// Writes the <c>docker service ps</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="tasks">The swarm's tasks.</param>
        /// <param name="services">
        /// The swarm's services, used to resolve a task's service name. Null when
        /// the caller has not listed them, in which case the column reads as
        /// unknown rather than the task being dropped.
        /// </param>
        /// <param name="nodes">
        /// The swarm's nodes, used to resolve a task's node name, on the same terms
        /// as <paramref name="services"/>.
        /// </param>
        internal static void WriteTasks(
            CliConsole console,
            IEnumerable<TaskResponse> tasks,
            IEnumerable<SwarmServiceResponse>? services = null,
            IEnumerable<SwarmNodeResponse>? nodes = null)
        {
            Dictionary<string, SwarmServiceResponse> serviceById = new(StringComparer.Ordinal);
            if (services is not null)
            {
                foreach (SwarmServiceResponse service in services)
                    serviceById[service.Id] = service;
            }

            Dictionary<string, string> nodeNames = new(StringComparer.Ordinal);
            if (nodes is not null)
            {
                foreach (SwarmNodeResponse node in nodes)
                {
                    nodeNames[node.Id] = StringProperty(node.Specification, "Hostname")
                        ?? ShortId(node.Id);
                }
            }

            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<string[]> rows = [];
            foreach (TaskResponse task in tasks)
            {
                serviceById.TryGetValue(task.ServiceId, out SwarmServiceResponse? service);
                string serviceName = service is null
                    ? string.Empty
                    : ServiceName(service);
                string name = string.IsNullOrEmpty(serviceName)
                    ? ShortId(task.Id)
                    : serviceName
                        + "."
                        + task.Slot.ToString(CultureInfo.InvariantCulture)
                        + "."
                        + ShortId(task.Id);
                string node = nodeNames.TryGetValue(task.NodeId, out string? hostname)
                    ? hostname
                    : ShortId(task.NodeId);
                rows.Add(
                [
                    ShortId(task.Id),
                    name,
                    TaskImage(task),
                    node,
                    task.DesiredState,
                    TaskCurrentState(task, now),
                    task.Status?.Error ?? string.Empty,
                    service is null ? string.Empty : ServicePorts(service),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                [
                    "ID",
                    "NAME",
                    "IMAGE",
                    "NODE",
                    "DESIRED STATE",
                    "CURRENT STATE",
                    "ERROR",
                    "PORTS",
                ],
                rows);
        }

        /// <summary>
        /// Writes the <c>docker secret ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="secrets">The swarm's secrets.</param>
        internal static void WriteSecrets(
            CliConsole console,
            IEnumerable<SecretResponse> secrets)
        {
            List<string[]> rows = [];
            foreach (SecretResponse secret in secrets)
            {
                rows.Add(
                [
                    ShortId(secret.Id),
                    secret.Specification?.Name ?? ShortId(secret.Id),
                    secret.Specification?.Driver?.Name ?? string.Empty,
                    Ago(secret.CreatedAt),
                    Ago(secret.UpdatedAt),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["ID", "NAME", "DRIVER", "CREATED", "UPDATED"],
                rows);
        }

        /// <summary>
        /// Writes the <c>docker config ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="configs">The swarm's configs.</param>
        internal static void WriteConfigs(
            CliConsole console,
            IEnumerable<ConfigResponse> configs)
        {
            List<string[]> rows = [];
            foreach (ConfigResponse config in configs)
            {
                rows.Add(
                [
                    ShortId(config.Id),
                    config.Specification?.Name ?? ShortId(config.Id),
                    Ago(config.CreatedAt),
                    Ago(config.UpdatedAt),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["ID", "NAME", "CREATED", "UPDATED"],
                rows);
        }

        private static string ShortId(string id)
        {
            const string prefix = "sha256:";
            if (id.StartsWith(prefix, StringComparison.Ordinal))
                id = id[prefix.Length..];

            return id.Length <= 12 ? id : id[..12];
        }

        private static void WriteJson<T>(CliConsole console, T value)
        {
            console.Out.WriteLine(JsonSerializer.Serialize(value, jsonOptions));
        }

        private static void WriteText(CliConsole console, string text)
        {
            console.Out.Write(text);
            if (!text.EndsWith('\n'))
                console.Out.WriteLine();
        }

        private static void WriteError(CliConsole console, Exception exception)
        {
            console.Error(CliFailures.Describe(exception));
        }

        private static void RequireValue(string? value, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new DockerConfigurationException(message);
        }

        private static void RequireValues(
            IReadOnlyCollection<string> values,
            string message)
        {
            if (values.Count == 0)
                throw new DockerConfigurationException(message);
        }

        private sealed class ServiceOptions
        {
            private ServiceOptions(
                Option<string?> name,
                Option<string[]> labels,
                Option<string?> taskTemplate,
                Option<string?> mode,
                Option<string?> endpointSpec,
                Option<string?> networks,
                Option<string?> updateConfig,
                Option<int?> replicas)
            {
                this.Name = name;
                this.Labels = labels;
                this.TaskTemplate = taskTemplate;
                this.Mode = mode;
                this.EndpointSpec = endpointSpec;
                this.Networks = networks;
                this.UpdateConfig = updateConfig;
                this.Replicas = replicas;
            }

            public Option<string?> Name
            {
                get;
            }

            public Option<string[]> Labels
            {
                get;
            }

            public Option<string?> TaskTemplate
            {
                get;
            }

            public Option<string?> Mode
            {
                get;
            }

            public Option<string?> EndpointSpec
            {
                get;
            }

            public Option<string?> Networks
            {
                get;
            }

            public Option<string?> UpdateConfig
            {
                get;
            }

            public Option<int?> Replicas
            {
                get;
            }

            public static ServiceOptions Create()
            {
                Option<string?> name = new("--name")
                {
                    Description = "Service name.",
                };
                Option<string[]> labels = LabelOption("Service label as NAME=VALUE.");
                Option<string?> taskTemplate = new("--task-template")
                {
                    Description = "Service task template as a JSON object.",
                };
                Option<string?> mode = new("--mode")
                {
                    Description = "Service mode as a JSON object.",
                };
                Option<string?> endpointSpec = new("--endpoint-spec")
                {
                    Description = "Service endpoint specification as JSON.",
                };
                Option<string?> networks = new("--networks")
                {
                    Description = "Service network attachments as JSON.",
                };
                Option<string?> updateConfig = new("--update-config")
                {
                    Description = "Service update configuration as JSON.",
                };
                Option<int?> replicas = new("--replicas", "-N")
                {
                    Description = "Desired replicated task count.",
                };
                return new ServiceOptions(
                    name,
                    labels,
                    taskTemplate,
                    mode,
                    endpointSpec,
                    networks,
                    updateConfig,
                    replicas);
            }

            public void AddTo(Command command)
            {
                command.Options.Add(this.Name);
                command.Options.Add(this.Labels);
                command.Options.Add(this.TaskTemplate);
                command.Options.Add(this.Mode);
                command.Options.Add(this.EndpointSpec);
                command.Options.Add(this.Networks);
                command.Options.Add(this.UpdateConfig);
                command.Options.Add(this.Replicas);
            }
        }

        private sealed class StackFlags
        {
            private StackFlags(
                Option<string[]> files,
                Option<string?> projectName,
                Option<string?> projectDirectory,
                Option<string[]> envFiles,
                Option<string[]> valuesFiles,
                Option<string[]> profiles,
                Option<string[]> environment,
                Option<bool> sprig)
            {
                this.Files = files;
                this.ProjectName = projectName;
                this.ProjectDirectory = projectDirectory;
                this.EnvFiles = envFiles;
                this.ValuesFiles = valuesFiles;
                this.Profiles = profiles;
                this.Environment = environment;
                this.Sprig = sprig;
            }

            public Option<string[]> Files
            {
                get;
            }

            public Option<string?> ProjectName
            {
                get;
            }

            public Option<string?> ProjectDirectory
            {
                get;
            }

            public Option<string[]> EnvFiles
            {
                get;
            }

            public Option<string[]> ValuesFiles
            {
                get;
            }

            public Option<string[]> Profiles
            {
                get;
            }

            public Option<string[]> Environment
            {
                get;
            }

            public Option<bool> Sprig
            {
                get;
            }

            public static StackFlags Create()
            {
                Option<string[]> files = new("--file", "--compose-file", "-f")
                {
                    Description = "Compose file. Repeat to merge files.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string?> projectName = new("--project-name", "-p")
                {
                    Description = "Compose project and stack name.",
                };
                Option<string?> projectDirectory = new("--project-directory")
                {
                    Description = "Base directory for relative Compose files.",
                };
                Option<string[]> envFiles = new("--env-file")
                {
                    Description = "Dotenv file for Compose interpolation.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string[]> valuesFiles = new("--values")
                {
                    Description = "JSON or YAML values for .gotmpl Compose files.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string[]> profiles = new("--profile")
                {
                    Description = "Compose profile to enable. Repeat for more profiles.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string[]> environment = new("--environment", "-e")
                {
                    Description = "Extra variable as NAME=VALUE. Repeat for more variables.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<bool> sprig = new("--sprig")
                {
                    Description = "Render safe Go templates before Compose interpolation.",
                };
                return new StackFlags(
                    files,
                    projectName,
                    projectDirectory,
                    envFiles,
                    valuesFiles,
                    profiles,
                    environment,
                    sprig);
            }

            public void AddTo(Command command)
            {
                command.Options.Add(this.Files);
                command.Options.Add(this.ProjectName);
                command.Options.Add(this.ProjectDirectory);
                command.Options.Add(this.EnvFiles);
                command.Options.Add(this.ValuesFiles);
                command.Options.Add(this.Profiles);
                command.Options.Add(this.Environment);
                command.Options.Add(this.Sprig);
            }

            public ComposeRequest Bind(ParseResult parseResult)
            {
                return new ComposeRequest
                {
                    Files = Values(parseResult, this.Files),
                    ProjectName = parseResult.GetValue(this.ProjectName),
                    ProjectDirectory = parseResult.GetValue(this.ProjectDirectory),
                    EnvFiles = Values(parseResult, this.EnvFiles),
                    ValuesFiles = Values(parseResult, this.ValuesFiles),
                    Profiles = Values(parseResult, this.Profiles),
                    Sprig = parseResult.GetValue(this.Sprig),
                    Environment = ReadEnvironment(parseResult, this.Environment),
                };
            }

            private static IReadOnlyDictionary<string, string?> ReadEnvironment(
                ParseResult parseResult,
                Option<string[]> option)
            {
                Dictionary<string, string?> values = new(StringComparer.Ordinal);
                foreach (string pair in Values(parseResult, option))
                {
                    int split = pair.IndexOf('=', StringComparison.Ordinal);
                    if (split <= 0)
                    {
                        throw new DockerConfigurationException(
                            $"Environment entry '{pair}' must use NAME=VALUE.");
                    }

                    values[pair[..split]] = pair[(split + 1)..];
                }

                return values;
            }
        }
    }
}
