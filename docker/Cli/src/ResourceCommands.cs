using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Network, volume, system, plugin, and context commands for ndocker.
    /// </summary>
    public static class ResourceCommands
    {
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
        /// Adds resource commands to <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            root.Subcommands.Add(NetworkCommand());
            root.Subcommands.Add(VolumeCommand());
            root.Subcommands.Add(SystemCommand());
            root.Subcommands.Add(PluginCommand());
            root.Subcommands.Add(ContextCommand());
            root.Subcommands.Add(EventsCommand());
        }

        private static Command NetworkCommand()
        {
            ResourceFlags flags = ResourceFlags.Create();
            Command command = new(
                "network",
                "Manage Docker networks. Place group flags before the subcommand.");
            flags.AddTo(command);
            command.Subcommands.Add(NetworkListCommand(flags));
            command.Subcommands.Add(NetworkInspectCommand(flags));
            command.Subcommands.Add(NetworkCreateCommand(flags));
            command.Subcommands.Add(NetworkRemoveCommand(flags));
            command.Subcommands.Add(NetworkConnectCommand(flags));
            command.Subcommands.Add(NetworkDisconnectCommand(flags));
            return command;
        }

        private static Command NetworkListCommand(ResourceFlags flags)
        {
            Command command = new("ls", "List networks.");
            Option<List<string>> filter = FilterOption();
            command.Options.Add(filter);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    NetworkListParameters parameters = new()
                    {
                        Filters = ReadFilters(parseResult, filter),
                    };
                    IList<NetworkResponse> networks = await client.Networks
                        .ListNetworksAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    WriteNetworks(console, networks);
                    return 0;
                });
            return command;
        }

        private static Command NetworkInspectCommand(ResourceFlags flags)
        {
            Command command = new("inspect", "Inspect a network.");
            Argument<string> network = RequiredArgument(
                "network",
                "Network name or ID.");
            command.Arguments.Add(network);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        parseResult.GetRequiredValue(network),
                        DockerInspectObjectType.Network,
                        cancellationToken).ConfigureAwait(false);
                });
            return command;
        }

        private static Command NetworkCreateCommand(ResourceFlags flags)
        {
            Command command = new("create", "Create a network.");
            Argument<string> name = RequiredArgument("name", "Network name.");
            Option<string?> driver = new("--driver", "-d")
            {
                Description = "Network driver.",
            };
            Option<bool?> internalNetwork = new("--internal")
            {
                Description = "Create an internal network.",
            };
            Option<bool?> attachable = new("--attachable")
            {
                Description = "Allow manual container attachment.",
            };
            Option<List<string>> options = KeyValueOption(
                "--opt",
                "-o",
                "Driver option as KEY=VALUE. Repeat for multiple options.");
            Option<List<string>> labels = KeyValueOption(
                "--label",
                "-l",
                "Network label as KEY or KEY=VALUE. Repeat for multiple labels.");
            command.Arguments.Add(name);
            command.Options.Add(driver);
            command.Options.Add(internalNetwork);
            command.Options.Add(attachable);
            command.Options.Add(options);
            command.Options.Add(labels);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    NetworkCreateParameters parameters = new()
                    {
                        Name = parseResult.GetRequiredValue(name),
                        Driver = parseResult.GetValue(driver),
                        Internal = parseResult.GetValue(internalNetwork),
                        Attachable = parseResult.GetValue(attachable),
                        Options = ReadMap(parseResult, options, requireValue: true),
                        Labels = ReadMap(parseResult, labels, requireValue: false),
                    };
                    NetworkCreateResponse response = await client.Networks
                        .CreateNetworkAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    console.WriteLine(response.Id);
                    if (!string.IsNullOrWhiteSpace(response.Warning))
                        console.Error(response.Warning);

                    return 0;
                });
            return command;
        }

        private static Command NetworkRemoveCommand(ResourceFlags flags)
        {
            Command command = new("rm", "Remove a network.");
            Argument<string> network = RequiredArgument(
                "network",
                "Network name or ID.");
            command.Arguments.Add(network);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    await client.Networks
                        .RemoveNetworkAsync(
                            parseResult.GetRequiredValue(network),
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command NetworkConnectCommand(ResourceFlags flags)
        {
            Command command = new("connect", "Connect a container to a network.");
            Argument<string> network = RequiredArgument(
                "network",
                "Network name or ID.");
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Option<List<string>> aliases = RepeatedOption(
                "--alias",
                "-a",
                "Network alias. Repeat for multiple aliases.");
            Option<string?> ipv4 = new("--ip")
            {
                Description = "IPv4 address for the container endpoint.",
            };
            Option<string?> ipv6 = new("--ip6")
            {
                Description = "IPv6 address for the container endpoint.",
            };
            command.Arguments.Add(network);
            command.Arguments.Add(container);
            command.Options.Add(aliases);
            command.Options.Add(ipv4);
            command.Options.Add(ipv6);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    IReadOnlyList<string>? aliasValues = Values(parseResult, aliases);
                    string? ipv4Address = parseResult.GetValue(ipv4);
                    string? ipv6Address = parseResult.GetValue(ipv6);
                    NetworkEndpointConfiguration? endpoint = null;
                    if (aliasValues is not null
                        || ipv4Address is not null
                        || ipv6Address is not null)
                    {
                        endpoint = new NetworkEndpointConfiguration
                        {
                            Aliases = aliasValues,
                            Ipv4Address = ipv4Address,
                            Ipv6Address = ipv6Address,
                        };
                    }

                    NetworkConnectParameters parameters = new()
                    {
                        Container = parseResult.GetRequiredValue(container),
                        EndpointConfiguration = endpoint,
                    };
                    await client.Networks
                        .ConnectNetworkAsync(
                            parseResult.GetRequiredValue(network),
                            parameters,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command NetworkDisconnectCommand(ResourceFlags flags)
        {
            Command command = new(
                "disconnect",
                "Disconnect a container from a network.");
            Argument<string> network = RequiredArgument(
                "network",
                "Network name or ID.");
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Option<bool?> force = ForceOption("Force disconnection.");
            command.Arguments.Add(network);
            command.Arguments.Add(container);
            command.Options.Add(force);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    NetworkDisconnectParameters parameters = new()
                    {
                        Container = parseResult.GetRequiredValue(container),
                        Force = parseResult.GetValue(force),
                    };
                    await client.Networks
                        .DisconnectNetworkAsync(
                            parseResult.GetRequiredValue(network),
                            parameters,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command VolumeCommand()
        {
            ResourceFlags flags = ResourceFlags.Create();
            Command command = new(
                "volume",
                "Manage Docker volumes. Place group flags before the subcommand.");
            flags.AddTo(command);
            command.Subcommands.Add(VolumeListCommand(flags));
            command.Subcommands.Add(VolumeInspectCommand(flags));
            command.Subcommands.Add(VolumeCreateCommand(flags));
            command.Subcommands.Add(VolumeRemoveCommand(flags));
            return command;
        }

        private static Command VolumeListCommand(ResourceFlags flags)
        {
            Command command = new("ls", "List volumes.");
            Option<List<string>> filter = FilterOption();
            command.Options.Add(filter);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    VolumeListParameters parameters = new()
                    {
                        Filters = ReadFilters(parseResult, filter),
                    };
                    VolumeListResponse response = await client.Volumes
                        .ListVolumesAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    WriteVolumes(console, response);
                    return 0;
                });
            return command;
        }

        private static Command VolumeInspectCommand(ResourceFlags flags)
        {
            Command command = new("inspect", "Inspect a volume.");
            Argument<string> volume = RequiredArgument("volume", "Volume name.");
            command.Arguments.Add(volume);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        parseResult.GetRequiredValue(volume),
                        DockerInspectObjectType.Volume,
                        cancellationToken).ConfigureAwait(false);
                });
            return command;
        }

        private static Command VolumeCreateCommand(ResourceFlags flags)
        {
            Command command = new("create", "Create a volume.");
            Argument<string?> name = OptionalArgument("name", "Optional volume name.");
            Option<string?> driver = new("--driver", "-d")
            {
                Description = "Volume driver.",
            };
            Option<List<string>> driverOptions = KeyValueOption(
                "--opt",
                "-o",
                "Driver option as KEY=VALUE. Repeat for multiple options.");
            Option<List<string>> labels = KeyValueOption(
                "--label",
                "-l",
                "Volume label as KEY or KEY=VALUE. Repeat for multiple labels.");
            command.Arguments.Add(name);
            command.Options.Add(driver);
            command.Options.Add(driverOptions);
            command.Options.Add(labels);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    VolumeCreateParameters parameters = new()
                    {
                        Name = parseResult.GetValue(name),
                        Driver = parseResult.GetValue(driver),
                        DriverOptions = ReadMap(
                            parseResult,
                            driverOptions,
                            requireValue: true),
                        Labels = ReadMap(parseResult, labels, requireValue: false),
                    };
                    VolumeResponse response = await client.Volumes
                        .CreateVolumeAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    console.WriteLine(response.Name);
                    return 0;
                });
            return command;
        }

        private static Command VolumeRemoveCommand(ResourceFlags flags)
        {
            Command command = new("rm", "Remove a volume.");
            Argument<string> volume = RequiredArgument("volume", "Volume name.");
            Option<bool?> force = ForceOption("Force removal.");
            command.Arguments.Add(volume);
            command.Options.Add(force);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    await client.Volumes
                        .RemoveVolumeAsync(
                            parseResult.GetRequiredValue(volume),
                            parseResult.GetValue(force),
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command SystemCommand()
        {
            ResourceFlags flags = ResourceFlags.Create();
            Command command = new(
                "system",
                "Manage Docker system information. Place group flags before the subcommand.");
            flags.AddTo(command);
            command.Subcommands.Add(SystemDiskUsageCommand(flags));
            command.Subcommands.Add(SystemEventsCommand(flags));
            return command;
        }

        private static Command SystemDiskUsageCommand(ResourceFlags flags)
        {
            Command command = new("df", "Print Docker disk-usage information.");
            Option<bool> verbose = new("--verbose", "-v")
            {
                Description = "Show detailed space usage.",
            };
            command.Options.Add(verbose);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    DockerDiskUsageResponse usage = await client.System
                        .GetDiskUsageAsync(cancellationToken)
                        .ConfigureAwait(false);
                    if (parseResult.GetValue(verbose))
                        WriteDiskUsageVerbose(console, usage);
                    else
                        WriteDiskUsage(console, usage);

                    return 0;
                });
            return command;
        }

#pragma warning disable SA1202
        /// <summary>
        /// Builds the <c>events</c> command.
        /// </summary>
        /// <returns>A command that has not contacted the daemon.</returns>
        /// <remarks>
        /// Internal because <c>ResourceFlags</c> and the event line formatter are
        /// shared with the swarm event stream, and building the command in one place
        /// is what keeps the two from reporting different columns.
        /// </remarks>
        internal static Command EventsCommand()
        {
            ResourceFlags flags = ResourceFlags.Create();
            Command command = CreateEventsCommand(flags);
            flags.AddTo(command);
            return command;
        }
#pragma warning restore SA1202

        private static Command SystemEventsCommand(ResourceFlags flags)
        {
            return CreateEventsCommand(flags);
        }

        private static Command CreateEventsCommand(ResourceFlags flags)
        {
            Command command = new("events", "Stream Docker daemon events.");
            Option<string?> since = new("--since")
            {
                Description = "Show events after this timestamp or duration.",
            };
            Option<string?> until = new("--until")
            {
                Description = "Show events before this timestamp or duration.",
            };
            Option<List<string>> filter = FilterOption();
            command.Options.Add(since);
            command.Options.Add(until);
            command.Options.Add(filter);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    DockerEventsParameters parameters = new()
                    {
                        Since = parseResult.GetValue(since),
                        Until = parseResult.GetValue(until),
                        Filters = ReadFilters(parseResult, filter),
                    };
                    await foreach (DockerEventResponse item in client.System
                        .GetEventsAsync(parameters, cancellationToken)
                        .WithCancellation(cancellationToken)
                        .ConfigureAwait(false))
                    {
                        console.WriteLine(DockerCliText.FormatEvent(item));
                    }

                    return 0;
                });
            return command;
        }

        private static Command PluginCommand()
        {
            ResourceFlags flags = ResourceFlags.Create();
            Command command = new(
                "plugin",
                "Manage Docker plugins. Place group flags before the subcommand.");
            flags.AddTo(command);
            command.Subcommands.Add(PluginListCommand(flags));
            command.Subcommands.Add(PluginInspectCommand(flags));
            command.Subcommands.Add(PluginEnableCommand(flags));
            command.Subcommands.Add(PluginDisableCommand(flags));
            command.Subcommands.Add(PluginRemoveCommand(flags));
            command.Subcommands.Add(PluginSetCommand(flags));
            command.Subcommands.Add(PluginInstallCommand(flags));
            command.Subcommands.Add(PluginCreateCommand(flags));
            command.Subcommands.Add(PluginPushCommand(flags));
            command.Subcommands.Add(PluginUpgradeCommand(flags));
            return command;
        }

        private static Command ContextCommand()
        {
            Command command = new("context", "Inspect local Docker contexts.");
            command.Subcommands.Add(ContextListCommand());
            command.Subcommands.Add(ContextInspectCommand());
            command.Subcommands.Add(ContextShowCommand());
            return command;
        }

        private static Command ContextListCommand()
        {
            Command command = new("ls", "List local Docker contexts.");
            HandleLocal(
                command,
                parseResult => Task.FromResult(ListContexts(ConsoleFor(parseResult))));
            return command;
        }

        private static Command ContextInspectCommand()
        {
            Command command = new("inspect", "Inspect a local Docker context.");
            Argument<string> name = RequiredArgument("name", "Context name.");
            command.Arguments.Add(name);
            HandleLocal(
                command,
                parseResult => Task.FromResult(
                    InspectContext(
                        ConsoleFor(parseResult),
                        parseResult.GetRequiredValue(name))));
            return command;
        }

        private static Command ContextShowCommand()
        {
            Command command = new("show", "Print the current Docker context name.");
            HandleLocal(
                command,
                parseResult => Task.FromResult(ShowContext(ConsoleFor(parseResult))));
            return command;
        }

        private static Command PluginListCommand(ResourceFlags flags)
        {
            Command command = new("ls", "List installed plugins.");
            Option<List<string>> filter = FilterOption();
            command.Options.Add(filter);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    PluginListParameters parameters = new()
                    {
                        Filters = ReadFilters(parseResult, filter),
                    };
                    IList<PluginResponse> plugins = await client.Plugins
                        .ListPluginsAsync(parameters, cancellationToken)
                        .ConfigureAwait(false);
                    WritePlugins(console, plugins);
                    return 0;
                });
            return command;
        }

        private static Command PluginInspectCommand(ResourceFlags flags)
        {
            Command command = new("inspect", "Inspect an installed plugin.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            command.Arguments.Add(plugin);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        parseResult.GetRequiredValue(plugin),
                        DockerInspectObjectType.Plugin,
                        cancellationToken).ConfigureAwait(false);
                });
            return command;
        }

        private static Command PluginEnableCommand(ResourceFlags flags)
        {
            Command command = new("enable", "Enable an installed plugin.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            Option<long?> timeout = new("--timeout")
            {
                Description = "Enabling timeout in seconds.",
            };
            command.Arguments.Add(plugin);
            command.Options.Add(timeout);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    long? timeoutValue = parseResult.GetValue(timeout);
                    PluginEnableParameters? parameters = timeoutValue is null
                        ? null
                        : new PluginEnableParameters { Timeout = timeoutValue };
                    await client.Plugins
                        .EnablePluginAsync(
                            parseResult.GetRequiredValue(plugin),
                            parameters,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PluginDisableCommand(ResourceFlags flags)
        {
            Command command = new("disable", "Disable an installed plugin.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            Option<bool?> force = ForceOption("Force disablement.");
            command.Arguments.Add(plugin);
            command.Options.Add(force);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    bool? forceValue = parseResult.GetValue(force);
                    PluginDisableParameters? parameters = forceValue is null
                        ? null
                        : new PluginDisableParameters { Force = forceValue };
                    await client.Plugins
                        .DisablePluginAsync(
                            parseResult.GetRequiredValue(plugin),
                            parameters,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PluginRemoveCommand(ResourceFlags flags)
        {
            Command command = new("rm", "Remove an installed plugin.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            Option<bool?> force = ForceOption("Force removal.");
            command.Arguments.Add(plugin);
            command.Options.Add(force);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    bool? forceValue = parseResult.GetValue(force);
                    PluginRemoveParameters? parameters = forceValue is null
                        ? null
                        : new PluginRemoveParameters { Force = forceValue };
                    await client.Plugins
                        .RemovePluginAsync(
                            parseResult.GetRequiredValue(plugin),
                            parameters,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PluginSetCommand(ResourceFlags flags)
        {
            Command command = new("set", "Change plugin settings.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            Argument<string[]> settings = new("settings")
            {
                Description = "Plugin setting as KEY=VALUE. Repeat for multiple settings.",
                Arity = ArgumentArity.OneOrMore,
            };
            command.Arguments.Add(plugin);
            command.Arguments.Add(settings);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    string[] values = parseResult.GetRequiredValue(settings);
                    ValidateSettings(values);
                    PluginConfigureParameters parameters = new()
                    {
                        Arguments = values,
                    };
                    await client.Plugins
                        .ConfigurePluginAsync(
                            parseResult.GetRequiredValue(plugin),
                            parameters,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PluginInstallCommand(ResourceFlags flags)
        {
            Command command = new("install", "Install a plugin.");
            Argument<string> remote = RequiredArgument("remote", "Remote plugin reference.");
            Option<string?> name = new("--name")
            {
                Description = "Local plugin name.",
            };
            Option<List<string>> grants = GrantOption();
            Option<bool> grantAll = new("--grant-all")
            {
                Description = "Grant all privileges requested by the plugin.",
            };
            command.Arguments.Add(remote);
            command.Options.Add(name);
            command.Options.Add(grants);
            command.Options.Add(grantAll);
            Handle(
                command,
                flags,
                async (parseResult, client, console, cancellationToken) =>
                {
                    string remoteName = parseResult.GetRequiredValue(remote);
                    IReadOnlyList<PluginPrivilege> privileges =
                        await ResolvePrivilegesAsync(
                            client,
                            remoteName,
                            parseResult,
                            grants,
                            parseResult.GetValue(grantAll),
                            cancellationToken).ConfigureAwait(false);
                    PluginInstallParameters parameters = new()
                    {
                        Remote = remoteName,
                        Name = parseResult.GetValue(name),
                        Privileges = privileges,
                    };
                    await foreach (PluginProgressResponse response in client.Plugins
                        .InstallPluginAsync(parameters, cancellationToken)
                        .WithCancellation(cancellationToken)
                        .ConfigureAwait(false))
                    {
                        if (!string.IsNullOrWhiteSpace(response.Error))
                        {
                            console.Error(response.Error);
                            return 1;
                        }

                        if (!string.IsNullOrWhiteSpace(response.Status))
                            console.WriteLine(response.Status);
                    }

                    return 0;
                });
            return command;
        }

        private static Command PluginCreateCommand(ResourceFlags flags)
        {
            Command command = new("create", "Create a plugin from a tar archive.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            Argument<string> archive = RequiredArgument("archive", "Path to the plugin tar archive.");
            command.Arguments.Add(plugin);
            command.Arguments.Add(archive);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    string archivePath = parseResult.GetRequiredValue(archive);
                    await using Stream stream = File.OpenRead(archivePath);
                    await client.Plugins
                        .CreatePluginAsync(
                            parseResult.GetRequiredValue(plugin),
                            stream,
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PluginPushCommand(ResourceFlags flags)
        {
            Command command = new("push", "Push a plugin to its registry.");
            Argument<string> plugin = RequiredArgument("plugin", "Plugin name.");
            command.Arguments.Add(plugin);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    await client.Plugins
                        .PushPluginAsync(
                            parseResult.GetRequiredValue(plugin),
                            cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PluginUpgradeCommand(ResourceFlags flags)
        {
            Command command = new("upgrade", "Upgrade an installed plugin.");
            Argument<string> plugin = RequiredArgument("plugin", "Installed plugin name.");
            Option<string?> remote = new("--remote")
            {
                Description = "Remote plugin reference to use for the upgrade.",
            };
            Option<List<string>> grants = GrantOption();
            Option<bool> grantAll = new("--grant-all")
            {
                Description = "Grant all privileges requested by the plugin.",
            };
            command.Arguments.Add(plugin);
            command.Options.Add(remote);
            command.Options.Add(grants);
            command.Options.Add(grantAll);
            Handle(
                command,
                flags,
                async (parseResult, client, _, cancellationToken) =>
                {
                    string pluginName = parseResult.GetRequiredValue(plugin);
                    string remoteName = parseResult.GetValue(remote) ?? pluginName;
                    IReadOnlyList<PluginPrivilege> privileges =
                        await ResolvePrivilegesAsync(
                            client,
                            remoteName,
                            parseResult,
                            grants,
                            parseResult.GetValue(grantAll),
                            cancellationToken).ConfigureAwait(false);
                    PluginUpgradeParameters parameters = new()
                    {
                        Remote = remoteName,
                        Privileges = privileges,
                    };
                    await client.Plugins
                        .UpgradePluginAsync(pluginName, parameters, cancellationToken)
                        .ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static async Task<IReadOnlyList<PluginPrivilege>> ResolvePrivilegesAsync(
            DockerClient client,
            string remote,
            ParseResult parseResult,
            Option<List<string>> grants,
            bool grantAll,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<PluginPrivilege> explicitPrivileges = ReadPrivileges(
                parseResult,
                grants);
            if (!grantAll)
                return explicitPrivileges;

            if (explicitPrivileges.Count > 0)
            {
                throw new ArgumentException(
                    "Use either --grant or --grant-all, not both.");
            }

            IList<PluginPrivilege> allPrivileges = await client.Plugins
                .GetPrivilegesAsync(remote, cancellationToken)
                .ConfigureAwait(false);
            return allPrivileges.ToArray();
        }

        private static IReadOnlyList<PluginPrivilege> ReadPrivileges(
            ParseResult parseResult,
            Option<List<string>> grants)
        {
            IReadOnlyList<string>? values = Values(parseResult, grants);
            if (values is null || values.Count == 0)
                return [];

            Dictionary<string, List<string>> privileges = new(StringComparer.Ordinal);
            foreach (string grant in values)
            {
                int split = grant.IndexOf('=', StringComparison.Ordinal);
                string name = split < 0 ? grant : grant[..split];
                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new ArgumentException(
                        $"Plugin grant '{grant}' must include a privilege name.");
                }

                if (!privileges.TryGetValue(name, out List<string>? privilegeValues))
                {
                    privilegeValues = [];
                    privileges.Add(name, privilegeValues);
                }

                if (split >= 0 && split < grant.Length - 1)
                    privilegeValues.Add(grant[(split + 1)..]);
            }

            return privileges
                .Select(pair => new PluginPrivilege
                {
                    Name = pair.Key,
                    Values = pair.Value,
                })
                .ToArray();
        }

        private static void ValidateSettings(string[] settings)
        {
            foreach (string setting in settings)
            {
                if (setting.IndexOf('=', StringComparison.Ordinal) <= 0)
                {
                    throw new ArgumentException(
                        $"Plugin setting '{setting}' must use KEY=VALUE.");
                }
            }
        }

        private static void Handle(
            Command command,
            ResourceFlags flags,
            Func<ParseResult, DockerClient, CliConsole, CancellationToken, Task<int>> action)
        {
            command.SetAction(
                async (ParseResult parseResult, CancellationToken cancellationToken) =>
                {
                    CliInvocation.Apply(parseResult);
                    CliConsole console = ConsoleFor(parseResult);
                    try
                    {
                        using DockerClient client = DockerClients.Create(
                            parseResult.GetValue(flags.Host),
                            parseResult.GetValue(flags.Context));
                        return await action(
                            parseResult,
                            client,
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        WriteError(console, exception);
                        return 1;
                    }
                });
        }

        private static void HandleLocal(
            Command command,
            Func<ParseResult, Task<int>> action)
        {
            command.SetAction(
                async (ParseResult parseResult, CancellationToken _) =>
                {
                    CliInvocation.Apply(parseResult);
                    CliConsole console = ConsoleFor(parseResult);
                    try
                    {
                        return await action(parseResult).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        WriteError(console, exception);
                        return 1;
                    }
                });
        }

        private static Option<List<string>> FilterOption()
        {
            return new Option<List<string>>("--filter", "-f")
            {
                Description = "Filter as KEY=VALUE. Repeat for multiple filters.",
                Arity = ArgumentArity.OneOrMore,
            };
        }

        private static Option<List<string>> KeyValueOption(
            string name,
            string alias,
            string description)
        {
            return new Option<List<string>>(name, alias)
            {
                Description = description,
                Arity = ArgumentArity.OneOrMore,
            };
        }

        private static Option<List<string>> RepeatedOption(
            string name,
            string alias,
            string description)
        {
            return new Option<List<string>>(name, alias)
            {
                Description = description,
                Arity = ArgumentArity.OneOrMore,
            };
        }

        private static Option<List<string>> GrantOption()
        {
            return new Option<List<string>>("--grant")
            {
                Description =
                    "Grant a privilege as NAME or NAME=VALUE. "
                    + "Repeat for multiple grants.",
                Arity = ArgumentArity.OneOrMore,
            };
        }

        private static Option<bool?> ForceOption(string description)
        {
            return new Option<bool?>("--force", "-f")
            {
                Description = description,
            };
        }

        private static Argument<string> RequiredArgument(
            string name,
            string description)
        {
            return new Argument<string>(name)
            {
                Description = description,
            };
        }

        private static Argument<string?> OptionalArgument(
            string name,
            string description)
        {
            return new Argument<string?>(name)
            {
                Description = description,
                Arity = ArgumentArity.ZeroOrOne,
            };
        }

        private static List<string>? Values(
            ParseResult parseResult,
            Option<List<string>> option)
        {
            return parseResult.GetValue(option);
        }

        private static IReadOnlyDictionary<string, string>? ReadMap(
            ParseResult parseResult,
            Option<List<string>> option,
            bool requireValue)
        {
            IReadOnlyList<string>? values = Values(parseResult, option);
            if (values is null || values.Count == 0)
                return null;

            Dictionary<string, string> map = new(StringComparer.Ordinal);
            foreach (string pair in values)
            {
                int split = pair.IndexOf('=', StringComparison.Ordinal);
                if ((requireValue && split <= 0) || (!requireValue && split == 0))
                {
                    throw new ArgumentException(
                        $"Option value '{pair}' must use "
                        + (requireValue ? "KEY=VALUE." : "KEY or KEY=VALUE."));
                }

                map[split < 0 ? pair : pair[..split]] =
                    split < 0 ? string.Empty : pair[(split + 1)..];
            }

            return map;
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>>? ReadFilters(
            ParseResult parseResult,
            Option<List<string>> option)
        {
            IReadOnlyList<string>? values = Values(parseResult, option);
            if (values is null || values.Count == 0)
                return null;

            Dictionary<string, List<string>> filters = new(StringComparer.Ordinal);
            foreach (string pair in values)
            {
                int split = pair.IndexOf('=', StringComparison.Ordinal);
                if (split <= 0)
                {
                    throw new ArgumentException(
                        $"Filter '{pair}' must use KEY=VALUE.");
                }

                string key = pair[..split];
                if (!filters.TryGetValue(key, out List<string>? filterValues))
                {
                    filterValues = [];
                    filters.Add(key, filterValues);
                }

                filterValues.Add(pair[(split + 1)..]);
            }

            return filters.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<string>)pair.Value,
                StringComparer.Ordinal);
        }

        private static CliConsole ConsoleFor(ParseResult parseResult)
        {
            InvocationConfiguration configuration = parseResult.InvocationConfiguration;
            return CliConsole.Create(configuration.Output, configuration.Error);
        }

        private static int ListContexts(CliConsole console)
        {
            IReadOnlyList<DockerContext> contexts = DockerContextResolver.List();
            string? current = DockerContextResolver.Resolve(
                new DockerContextResolverOptions()).ContextName;
            WriteContexts(console, contexts, current);
            return 0;
        }

        private static int InspectContext(CliConsole console, string name)
        {
            return WriteContextInspection(
                console,
                name,
                DockerContextResolver.Get(name));
        }

        private static int ShowContext(CliConsole console)
        {
            DockerEndpointResolution resolution = DockerContextResolver.Resolve(
                new DockerContextResolverOptions());
            console.WriteLine(resolution.ContextName ?? "default");
            return 0;
        }

        private static void WriteNetworks(
            CliConsole console,
            IList<NetworkResponse> networks)
        {
            List<string[]> rows = new(networks.Count);
            foreach (NetworkResponse network in networks)
            {
                rows.Add(
                [
                    ShortId(network.Id),
                    network.Name,
                    network.Driver,
                    network.Scope,
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["NETWORK ID", "NAME", "DRIVER", "SCOPE"],
                rows);
        }

        private static void WriteVolumes(
            CliConsole console,
            VolumeListResponse response)
        {
            IReadOnlyList<VolumeResponse> volumes = response.Volumes ?? [];
            List<string[]> rows = new(volumes.Count);
            foreach (VolumeResponse volume in volumes)
            {
                rows.Add(
                [
                    volume.Driver ?? string.Empty,
                    volume.Name ?? string.Empty,
                ]);
            }

            IReadOnlyList<string> warnings = response.Warnings ?? [];
            foreach (string warning in warnings)
            {
                if (!string.IsNullOrWhiteSpace(warning))
                    console.Error(warning);
            }

            DockerCliText.WriteTable(
                console,
                ["DRIVER", "VOLUME NAME"],
                rows);
        }

#pragma warning disable SA1202 // Table writers stay with the other formatters.
        /// <summary>
        /// Writes the <c>docker plugin ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="plugins">The installed plugins.</param>
        internal static void WritePlugins(
            CliConsole console,
            IList<PluginResponse> plugins)
        {
            List<string[]> rows = new(plugins.Count);
            foreach (PluginResponse plugin in plugins)
            {
                rows.Add(
                [
                    ShortId(plugin.Id),
                    plugin.Name,
                    plugin.Config?.Description ?? string.Empty,
                    plugin.Enabled ? "true" : "false",
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["ID", "NAME", "DESCRIPTION", "ENABLED"],
                rows);
        }

        /// <summary>
        /// Writes the <c>docker context ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="contexts">The contexts found in the local context directory.</param>
        /// <param name="currentName">
        /// The context in use, or null when none is. The current row is marked with
        /// an asterisk, which is how a reader tells which host a later command
        /// would reach.
        /// </param>
        /// <remarks>
        /// Contexts are read from the local context store rather than from the
        /// daemon, so this command works with no daemon at all.
        /// </remarks>
        internal static void WriteContexts(
            CliConsole console,
            IReadOnlyList<DockerContext> contexts,
            string? currentName)
        {
            List<string[]> rows = new(contexts.Count);
            foreach (DockerContext context in contexts)
            {
                string name = context.Name;
                if (string.Equals(name, currentName, StringComparison.Ordinal))
                    name += " *";

                rows.Add(
                [
                    name,
                    context.Description ?? string.Empty,
                    context.Endpoint.ToString(),
                    string.Empty,
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["NAME", "DESCRIPTION", "DOCKER ENDPOINT", "ERROR"],
                rows);
        }

        /// <summary>
        /// Reports that a named context is not in the local context store.
        /// </summary>
        /// <param name="console">The console to write the error to.</param>
        /// <param name="name">The context name the caller asked for.</param>
        /// <param name="contexts">The contexts that do exist.</param>
        /// <returns>One, because the caller asked for something that is not there.</returns>
        /// <remarks>
        /// Separate from the overload that inspects a found context so the "no such
        /// context" path is one method rather than a branch in the caller, and a
        /// test can assert the message without building a store.
        /// </remarks>
        internal static int WriteContextInspection(
            CliConsole console,
            string name,
            IReadOnlyList<DockerContext> contexts)
        {
            DockerContext? context = contexts.FirstOrDefault(
                item => string.Equals(
                    item.Name,
                    name,
                    StringComparison.Ordinal));
            return WriteContextInspection(console, name, context);
        }

        /// <summary>
        /// Writes one context as indented JSON.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="name">The context name being inspected.</param>
        /// <param name="context">The context, or null when the name was not found.</param>
        /// <returns>Zero when the context was written, and one when it was not found.</returns>
        internal static int WriteContextInspection(
            CliConsole console,
            string name,
            DockerContext? context)
        {
            if (context is null)
            {
                console.Error($"Docker context '{name}' was not found.");
                return 1;
            }

            JsonObject document = new()
            {
                ["Name"] = context.Name,
                ["Metadata"] = new JsonObject
                {
                    ["Description"] = context.Description ?? string.Empty,
                },
                ["Endpoints"] = new JsonObject
                {
                    ["docker"] = new JsonObject
                    {
                        ["Host"] = context.Endpoint.ToString(),
                        ["SkipTLSVerify"] = !context.UseTls,
                    },
                },
                ["TLSMaterial"] = new JsonObject(),
                ["Storage"] = new JsonObject
                {
                    ["MetadataPath"] = string.Empty,
                    ["TLSPath"] = context.CertificatePath ?? string.Empty,
                },
            };
            DockerCliText.WriteRawInspect(
                console,
                JsonSerializer.SerializeToElement(document));
            return 0;
        }
#pragma warning restore SA1202

        /// <summary>
        /// Writes the <c>docker system df</c> summary.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="usage">The daemon's disk usage response.</param>
        internal static void WriteDiskUsage(
            CliConsole console,
            DockerDiskUsageResponse usage)
        {
            ArgumentNullException.ThrowIfNull(usage);
            int activeImages = 0;
            long imageReclaimable = 0;
            foreach (ImagesListResponse image in usage.Images)
            {
                if (image.Containers > 0)
                {
                    activeImages++;
                    continue;
                }

                if (image.Size > 0)
                    imageReclaimable += image.Size;
            }

            int activeContainers = 0;
            long containerSize = 0;
            long containerReclaimable = 0;
            foreach (ContainerListResponse container in usage.Containers)
            {
                long size = container.SizeRw ?? 0;
                if (size > 0)
                    containerSize += size;

                if (string.Equals(
                    container.State,
                    "running",
                    StringComparison.Ordinal))
                {
                    activeContainers++;
                    continue;
                }

                if (size > 0)
                    containerReclaimable += size;
            }

            int activeVolumes = 0;
            long volumeSize = 0;
            long volumeReclaimable = 0;
            foreach (JsonElement volume in usage.Volumes)
            {
                (long size, bool referenced) = VolumeUsage(volume);
                volumeSize += size;
                if (referenced)
                    activeVolumes++;
                else
                    volumeReclaimable += size;
            }

            int activeCache = 0;
            long cacheSize = 0;
            long cacheReclaimable = 0;
            foreach (BuildCacheRecord record in usage.BuildCache)
            {
                if (record.Size > 0)
                    cacheSize += record.Size;

                if (record.InUse)
                {
                    activeCache++;
                    continue;
                }

                if (record.Size > 0)
                    cacheReclaimable += record.Size;
            }

            DockerCliText.WriteTable(
                console,
                ["TYPE", "TOTAL", "ACTIVE", "SIZE", "RECLAIMABLE"],
                [
                    UsageRow(
                        "Images",
                        usage.Images.Count,
                        activeImages,
                        usage.LayersSize,
                        imageReclaimable),
                    UsageRow(
                        "Containers",
                        usage.Containers.Count,
                        activeContainers,
                        containerSize,
                        containerReclaimable),
                    UsageRow(
                        "Local Volumes",
                        usage.Volumes.Count,
                        activeVolumes,
                        volumeSize,
                        volumeReclaimable),
                    UsageRow(
                        "Build Cache",
                        usage.BuildCache.Count,
                        activeCache,
                        cacheSize,
                        cacheReclaimable),
                ]);
        }

        private static string[] UsageRow(
            string type,
            int total,
            int active,
            long size,
            long reclaimable)
        {
            return
            [
                type,
                Text(total),
                Text(active),
                DockerCliText.HumanSize(size),
                Reclaimable(size, reclaimable),
            ];
        }

        private static string Reclaimable(long total, long reclaimable)
        {
            if (total <= 0)
                return DockerCliText.HumanSize(0);

            double percent = Math.Round(
                reclaimable * 100d / total,
                MidpointRounding.AwayFromZero);
            return DockerCliText.HumanSize(reclaimable)
                + " ("
                + percent.ToString("0", CultureInfo.InvariantCulture)
                + "%)";
        }

        private static void WriteDiskUsageVerbose(
            CliConsole console,
            DockerDiskUsageResponse usage)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            console.WriteLine("Images space usage:");
            console.Out.WriteLine();
            List<string[]> images = [];
            foreach (ImagesListResponse image in usage.Images)
            {
                long shared = image.SharedSize > 0 ? image.SharedSize : 0;
                long unique = image.Size - shared;
                if (unique < 0)
                    unique = 0;

                string created = image.Created <= 0
                    ? string.Empty
                    : DockerCliText.Ago(image.Created, now);
                string id = ShortId(image.Id);
                string size = DockerCliText.HumanSize(image.Size);
                string sharedText = DockerCliText.HumanSize(shared);
                string uniqueText = DockerCliText.HumanSize(unique);
                string containerCount = Text(image.Containers);
                if (image.RepositoryTags.Count == 0)
                {
                    images.Add(
                    [
                        "<none>",
                        "<none>",
                        id,
                        created,
                        size,
                        sharedText,
                        uniqueText,
                        containerCount,
                    ]);
                    continue;
                }

                foreach (string tag in image.RepositoryTags)
                {
                    (string repository, string version) = SplitReference(tag);
                    images.Add(
                    [
                        repository,
                        version,
                        id,
                        created,
                        size,
                        sharedText,
                        uniqueText,
                        containerCount,
                    ]);
                }
            }

            DockerCliText.WriteTable(
                console,
                [
                    "REPOSITORY",
                    "TAG",
                    "IMAGE ID",
                    "CREATED",
                    "SIZE",
                    "SHARED SIZE",
                    "UNIQUE SIZE",
                    "CONTAINERS",
                ],
                images);
            console.Out.WriteLine();
            console.WriteLine("Containers space usage:");
            console.Out.WriteLine();
            List<string[]> containerRows = [];
            foreach (ContainerListResponse container in usage.Containers)
            {
                int volumes = container.Mounts.Count(
                    mount => string.Equals(
                        mount.Type,
                        "volume",
                        StringComparison.OrdinalIgnoreCase));
                containerRows.Add(
                [
                    ShortId(container.Id),
                    container.Image,
                    container.Command,
                    Text(volumes),
                    DockerCliText.HumanSize(container.SizeRw ?? 0),
                    container.Created <= 0
                        ? string.Empty
                        : DockerCliText.Ago(container.Created, now),
                    string.IsNullOrEmpty(container.Status)
                        ? container.State
                        : container.Status,
                    ContainerName(container.Names),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                [
                    "CONTAINER ID",
                    "IMAGE",
                    "COMMAND",
                    "LOCAL VOLUMES",
                    "SIZE",
                    "CREATED",
                    "STATUS",
                    "NAMES",
                ],
                containerRows);
            console.Out.WriteLine();
            console.WriteLine("Local Volumes space usage:");
            console.Out.WriteLine();
            List<string[]> volumeRows = [];
            foreach (JsonElement volume in usage.Volumes)
            {
                (long size, bool referenced) = VolumeUsage(volume);
                long links = referenced
                    ? LongProperty(volume, "UsageData", "RefCount")
                    : 0;
                volumeRows.Add(
                [
                    StringProperty(volume, "Name"),
                    Text(links),
                    DockerCliText.HumanSize(size),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["VOLUME NAME", "LINKS", "SIZE"],
                volumeRows);
            console.Out.WriteLine();
            console.WriteLine("Build cache usage:");
            console.Out.WriteLine();
            List<string[]> cache = [];
            foreach (BuildCacheRecord record in usage.BuildCache)
            {
                cache.Add(
                [
                    ShortId(record.Id),
                    record.Type,
                    DockerCliText.HumanSize(record.Size),
                    record.CreatedAt == default
                        ? string.Empty
                        : DockerCliText.Ago(record.CreatedAt.ToUnixTimeSeconds(), now),
                    record.LastUsedAt is null
                        ? string.Empty
                        : DockerCliText.Ago(
                            record.LastUsedAt.Value.ToUnixTimeSeconds(),
                            now),
                    Text(record.UsageCount),
                    record.Shared ? "true" : "false",
                ]);
            }

            DockerCliText.WriteTable(
                console,
                [
                    "CACHE ID",
                    "CACHE TYPE",
                    "SIZE",
                    "CREATED",
                    "LAST USED",
                    "USAGE",
                    "SHARED",
                ],
                cache);
        }

        private static (string repository, string tag) SplitReference(string reference)
        {
            int slash = reference.LastIndexOf('/');
            int colon = reference.LastIndexOf(':');
            if (colon <= slash)
                return (reference, "<none>");

            return (reference[..colon], reference[(colon + 1)..]);
        }

        private static string ContainerName(IReadOnlyList<string> names)
        {
            foreach (string name in names)
            {
                string trimmed = name.TrimStart('/');
                if (!trimmed.Contains('/', StringComparison.Ordinal))
                    return trimmed;
            }

            return string.Empty;
        }

        private static string StringProperty(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(name, out JsonElement value)
                || value.ValueKind != JsonValueKind.String)
            {
                return string.Empty;
            }

            return value.GetString() ?? string.Empty;
        }

        private static long LongProperty(
            JsonElement element,
            string objectName,
            string name)
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(objectName, out JsonElement child))
            {
                return 0;
            }

            if (child.ValueKind != JsonValueKind.Object
                || !child.TryGetProperty(name, out JsonElement value)
                || !value.TryGetInt64(out long number))
            {
                return 0;
            }

            return number;
        }

        private static (long size, bool referenced) VolumeUsage(JsonElement volume)
        {
            if (volume.ValueKind != JsonValueKind.Object
                || !volume.TryGetProperty("UsageData", out JsonElement usage)
                || usage.ValueKind != JsonValueKind.Object)
            {
                return (0, false);
            }

            long size = 0;
            if (usage.TryGetProperty("Size", out JsonElement sizeValue)
                && sizeValue.TryGetInt64(out long parsed)
                && parsed > 0)
            {
                size = parsed;
            }

            bool referenced = usage.TryGetProperty("RefCount", out JsonElement refs)
                && refs.TryGetInt64(out long count)
                && count > 0;
            return (size, referenced);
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

#pragma warning disable IDE0051 // Unreachable in the source too. Finding 4 of
        // .agents/findings-docker-cli.md, and kept verbatim so the port stays reviewable.
        private static void WriteJson<T>(CliConsole console, T value)
        {
            console.Out.WriteLine(JsonSerializer.Serialize(value, jsonOptions));
        }
#pragma warning restore IDE0051

        private static string ShortId(string id)
        {
            const string prefix = "sha256:";
            if (id.StartsWith(prefix, StringComparison.Ordinal))
                id = id[prefix.Length..];

            if (id.Length <= 12)
                return id;

            return id[..12];
        }

        private static string Text(long value)
            => value.ToString(CultureInfo.InvariantCulture);

        private static void WriteError(CliConsole console, Exception exception)
        {
            console.Error(CliFailures.Describe(exception));
        }

        private sealed class ResourceFlags
        {
            private ResourceFlags(
                Option<string?> host,
                Option<string?> context)
            {
                this.Host = host;
                this.Context = context;
            }

            public Option<string?> Host
            {
                get;
            }

            public Option<string?> Context
            {
                get;
            }

            public static ResourceFlags Create()
            {
                Option<string?> host = new("--host", "-H")
                {
                    Description = "Daemon socket to connect to.",
                };
                Option<string?> context = new("--context")
                {
                    Description = "Docker context name.",
                };
                return new ResourceFlags(host, context);
            }

            public void AddTo(Command command)
            {
                command.Options.Add(this.Host);
                command.Options.Add(this.Context);
            }
        }
    }
}
