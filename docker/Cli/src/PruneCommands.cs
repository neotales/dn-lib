using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text;

using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Prune commands for containers, images, networks, volumes, builds, and
    /// the Docker system.
    /// </summary>
    public static class PruneCommands
    {
        /// <summary>
        /// Adds prune subcommands to parents already on <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        /// <remarks>
        /// <c>network</c>, <c>volume</c>, and <c>system</c> are left unchanged
        /// when they are absent. <c>builder</c>, <c>container</c>, and
        /// <c>image</c> are created when those groups are absent.
        /// </remarks>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            Attach(root, "network", NetworkPruneCommand(), createParent: false);
            Attach(root, "volume", VolumePruneCommand(), createParent: false);
            Attach(root, "system", SystemPruneCommand(), createParent: false);
            Attach(root, "builder", BuilderPruneCommand(), createParent: true);
            Attach(root, "container", ContainerPruneCommand(), createParent: true);
            Attach(root, "image", ImagePruneCommand(), createParent: true);
        }

        /// <summary>
        /// Parses repeatable <c>KEY=VALUE</c> filters into Docker's map shape.
        /// </summary>
        /// <param name="values">Raw <c>--filter</c> values.</param>
        /// <returns>
        /// A map of filter name to values, or <see langword="null"/> when
        /// <paramref name="values"/> is empty.
        /// </returns>
        /// <exception cref="ArgumentException">
        /// A value does not use <c>KEY=VALUE</c>.
        /// </exception>
        internal static IReadOnlyDictionary<string, IReadOnlyList<string>>? ParseFilters(
            IReadOnlyList<string>? values)
        {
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

            return Freeze(filters);
        }

        /// <summary>
        /// Builds image-prune filters, including Docker's <c>dangling</c> value.
        /// </summary>
        /// <param name="all">
        /// <see langword="true"/> when <c>--all</c> is set.
        /// </param>
        /// <param name="values">Raw <c>--filter</c> values.</param>
        /// <returns>Filters passed to <see cref="ImagePruneParameters"/>.</returns>
        internal static IReadOnlyDictionary<string, IReadOnlyList<string>> ImagePruneFilters(
            bool all,
            IReadOnlyList<string>? values)
        {
            Dictionary<string, List<string>> filters = Copy(ParseFilters(values));
            string dangling = all ? "false" : "true";
            if (!filters.TryGetValue("dangling", out List<string>? danglingValues))
            {
                danglingValues = [];
                filters.Add("dangling", danglingValues);
            }

            danglingValues.Add(dangling);
            return Freeze(filters);
        }

        /// <summary>
        /// Returns the Docker confirmation line for <paramref name="warning"/>.
        /// </summary>
        /// <param name="warning">The resource-specific warning.</param>
        /// <returns>
        /// <paramref name="warning"/> followed by
        /// <c>Are you sure you want to continue? [y/N]</c>.
        /// </returns>
        internal static string Confirmation(string warning)
        {
            ArgumentNullException.ThrowIfNull(warning);
            const string question = "Are you sure you want to continue?";
            if (!warning.Contains(question, StringComparison.Ordinal))
            {
                if (!warning.EndsWith('\n'))
                    warning += "\n";

                warning += question;
            }

            return warning + " [y/N]";
        }

        /// <summary>
        /// Writes the prune warning and returns the non-force exit code.
        /// </summary>
        /// <param name="writer">The writer that receives the prompt.</param>
        /// <param name="warning">The resource-specific warning.</param>
        /// <returns>Always <c>1</c>. The prune API must not be called.</returns>
        internal static int RefuseUnforced(TextWriter writer, string warning)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(warning);
            writer.WriteLine(Confirmation(warning));
            return 1;
        }

        /// <summary>
        /// Returns the <c>docker system prune</c> confirmation body.
        /// </summary>
        /// <param name="all">
        /// <see langword="true"/> when unused images and build cache are included.
        /// </param>
        /// <param name="volumes">
        /// <see langword="true"/> when anonymous volumes are included.
        /// </param>
        /// <param name="filters">Filters listed in the confirmation.</param>
        /// <returns>The warning, without the <c>[y/N]</c> suffix.</returns>
        internal static string SystemWarning(
            bool all,
            bool volumes,
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters)
        {
            StringBuilder builder = new();
            builder.AppendLine("WARNING! This will remove:");
            builder.AppendLine("  - all stopped containers");
            builder.AppendLine(
                "  - all networks not used by at least one container");
            if (volumes)
            {
                builder.AppendLine(
                    "  - all anonymous volumes not used by at least one container");
            }

            if (all)
            {
                builder.AppendLine(
                    "  - all images without at least one container associated to them");
                builder.AppendLine("  - all build cache");
            }
            else
            {
                builder.AppendLine("  - all dangling images");
                builder.AppendLine("  - unused build cache");
            }

            List<string> listed = ListedFilters(filters);
            if (listed.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine("  Items to be pruned will be filtered with:");
                foreach (string filter in listed)
                    builder.AppendLine("  - " + filter);
            }

            builder.AppendLine();
            builder.Append("Are you sure you want to continue?");
            return builder.ToString();
        }

        /// <summary>
        /// Writes container prune results the way the Docker CLI does.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="response">The Engine prune report.</param>
        internal static void WriteContainerPrune(
            CliConsole console,
            ContainerPruneResponse response)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(response);
            WriteIds(console, "Deleted Containers:", response.ContainersDeleted);
            WriteReclaimed(console, response.SpaceReclaimed);
        }

        /// <summary>
        /// Writes image prune results, including untagged and deleted lines.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="response">The Engine prune report.</param>
        internal static void WriteImagePrune(
            CliConsole console,
            ImagePruneResponse response)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(response);
            WriteImageDeletions(console, response.ImagesDeleted);
            WriteReclaimed(console, response.SpaceReclaimed);
        }

        /// <summary>
        /// Writes network prune results. Networks do not report reclaimed space.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="response">The Engine prune report.</param>
        internal static void WriteNetworkPrune(
            CliConsole console,
            NetworkPruneResponse response)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(response);
            WriteIds(console, "Deleted Networks:", response.NetworksDeleted);
        }

        /// <summary>
        /// Writes volume prune results the way the Docker CLI does.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="response">The Engine prune report.</param>
        internal static void WriteVolumePrune(
            CliConsole console,
            VolumePruneResponse response)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(response);
            WriteIds(console, "Deleted Volumes:", response.VolumesDeleted);
            WriteReclaimed(console, response.SpaceReclaimed);
        }

        /// <summary>
        /// Writes build-cache prune results the way the Docker CLI does.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="response">The Engine prune report.</param>
        internal static void WriteBuilderPrune(
            CliConsole console,
            BuilderPruneResponse response)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(response);
            if (response.CachesDeleted.Count > 0)
            {
                console.WriteLine("Deleted build cache objects:");
                foreach (BuildCacheRecord cache in response.CachesDeleted)
                {
                    if (!string.IsNullOrEmpty(cache.Id))
                        console.WriteLine(cache.Id);
                }

                console.Out.WriteLine();
            }

            WriteReclaimed(console, response.SpaceReclaimed);
        }

        /// <summary>
        /// Writes system prune results the way the Docker CLI does.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="response">The Engine prune report.</param>
        internal static void WriteSystemPrune(
            CliConsole console,
            SystemPruneResponse response)
        {
            ArgumentNullException.ThrowIfNull(console);
            ArgumentNullException.ThrowIfNull(response);
            WriteIds(console, "Deleted Containers:", response.ContainersDeleted);
            WriteIds(console, "Deleted Networks:", response.NetworksDeleted);
            WriteIds(console, "Deleted Volumes:", response.VolumesDeleted);
            WriteIds(console, "Deleted Images:", response.ImagesDeleted);
            WriteReclaimed(console, response.SpaceReclaimed);
        }

        private static void Attach(
            RootCommand root,
            string name,
            Command prune,
            bool createParent)
        {
            Command? parent = Find(root, name);
            if (parent is null && !createParent)
                return;

            if (parent is null)
            {
                parent = CreateParent(name);
                root.Subcommands.Add(parent);
            }

            if (Find(parent, "prune") is not null)
                return;

            parent.Subcommands.Add(prune);
        }

        private static Command CreateParent(string name)
        {
            Command command = new(name, ParentDescription(name));
            command.Options.Add(HostOption());
            command.Options.Add(ContextOption());
            return command;
        }

        private static string ParentDescription(string name)
        {
            string text = name switch
            {
                "builder" => "Manage builds.",
                "container" => "Manage containers.",
                "image" => "Manage images.",
                _ => "Manage resources.",
            };
            return text + " Place group flags before the subcommand.";
        }

        private static Command ContainerPruneCommand()
        {
            Command command = new(
                "prune",
                "Remove all stopped containers");
            Option<bool> force = ForceOption();
            Option<List<string>> filter = FilterOption(
                "Provide filter values (e.g. \"until=<timestamp>\").");
            command.Options.Add(force);
            command.Options.Add(filter);
            Handle(
                command,
                force,
                static _ => ContainerWarning(),
                (parseResult, client, console, cancellationToken) =>
                    PruneContainersAsync(
                        parseResult,
                        filter,
                        client,
                        console,
                        cancellationToken));
            return command;
        }

        private static async Task<int> PruneContainersAsync(
            ParseResult parseResult,
            Option<List<string>> filter,
            DockerClient client,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            ContainerPruneResponse response = await client.Containers
                .PruneContainersAsync(
                    new ContainerPruneParameters
                    {
                        Filters = ParseFilters(parseResult.GetValue(filter)),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            WriteContainerPrune(console, response);
            return 0;
        }

        private static Command ImagePruneCommand()
        {
            Command command = new("prune", "Remove unused images");
            Option<bool> force = ForceOption();
            Option<bool> all = AllOption(
                "Remove all unused images, not just dangling ones.");
            Option<List<string>> filter = FilterOption(
                "Provide filter values (e.g. \"until=<timestamp>\").");
            command.Options.Add(force);
            command.Options.Add(all);
            command.Options.Add(filter);
            Handle(
                command,
                force,
                parseResult => ImageWarning(parseResult.GetValue(all)),
                (parseResult, client, console, cancellationToken) =>
                    PruneImagesAsync(
                        parseResult,
                        all,
                        filter,
                        client,
                        console,
                        cancellationToken));
            return command;
        }

        private static async Task<int> PruneImagesAsync(
            ParseResult parseResult,
            Option<bool> all,
            Option<List<string>> filter,
            DockerClient client,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            ImagePruneResponse response = await client.Images
                .PruneImagesAsync(
                    new ImagePruneParameters
                    {
                        Filters = ImagePruneFilters(
                            parseResult.GetValue(all),
                            parseResult.GetValue(filter)),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            WriteImagePrune(console, response);
            return 0;
        }

        private static Command NetworkPruneCommand()
        {
            Command command = new("prune", "Remove all unused networks");
            Option<bool> force = ForceOption();
            Option<List<string>> filter = FilterOption(
                "Provide filter values (e.g. \"until=<timestamp>\").");
            command.Options.Add(force);
            command.Options.Add(filter);
            Handle(
                command,
                force,
                static _ => NetworkWarning(),
                (parseResult, client, console, cancellationToken) =>
                    PruneNetworksAsync(
                        parseResult,
                        filter,
                        client,
                        console,
                        cancellationToken));
            return command;
        }

        private static async Task<int> PruneNetworksAsync(
            ParseResult parseResult,
            Option<List<string>> filter,
            DockerClient client,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            NetworkPruneResponse response = await client.Networks
                .PruneNetworksAsync(
                    new NetworkPruneParameters
                    {
                        Filters = ParseFilters(parseResult.GetValue(filter)),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            WriteNetworkPrune(console, response);
            return 0;
        }

        private static Command VolumePruneCommand()
        {
            Command command = new("prune", "Remove unused local volumes");
            Option<bool> force = ForceOption();
            Option<List<string>> filter = FilterOption(
                "Provide filter values (e.g. \"label=<label>\").");
            command.Options.Add(force);
            command.Options.Add(filter);
            Handle(
                command,
                force,
                static _ => VolumeWarning(),
                (parseResult, client, console, cancellationToken) =>
                    PruneVolumesAsync(
                        parseResult,
                        filter,
                        client,
                        console,
                        cancellationToken));
            return command;
        }

        private static async Task<int> PruneVolumesAsync(
            ParseResult parseResult,
            Option<List<string>> filter,
            DockerClient client,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            VolumePruneResponse response = await client.Volumes
                .PruneVolumesAsync(
                    new VolumePruneParameters
                    {
                        Filters = ParseFilters(parseResult.GetValue(filter)),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            WriteVolumePrune(console, response);
            return 0;
        }

        private static Command SystemPruneCommand()
        {
            Command command = new("prune", "Remove unused data");
            Option<bool> force = ForceOption();
            Option<bool> all = AllOption(
                "Remove all unused images not just dangling ones.");
            Option<bool> volumes = new("--volumes")
            {
                Description = "Prune anonymous volumes.",
            };
            Option<List<string>> filter = FilterOption(
                "Provide filter values (e.g. \"label=<key>=<value>\").");
            command.Options.Add(force);
            command.Options.Add(all);
            command.Options.Add(volumes);
            command.Options.Add(filter);
            Handle(
                command,
                force,
                parseResult => SystemPrompt(parseResult, all, volumes, filter),
                (parseResult, client, console, cancellationToken) =>
                    PruneSystemAsync(
                        parseResult,
                        all,
                        volumes,
                        filter,
                        client,
                        console,
                        cancellationToken));
            return command;
        }

        private static string SystemPrompt(
            ParseResult parseResult,
            Option<bool> all,
            Option<bool> volumes,
            Option<List<string>> filter)
        {
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters =
                ParseFilters(parseResult.GetValue(filter));
            if (parseResult.GetValue(volumes) && HasUntil(filters))
            {
                throw new ArgumentException(
                    "ERROR: The \"until\" filter is not supported with \"--volumes\".");
            }

            return SystemWarning(
                parseResult.GetValue(all),
                parseResult.GetValue(volumes),
                filters);
        }

        private static async Task<int> PruneSystemAsync(
            ParseResult parseResult,
            Option<bool> all,
            Option<bool> volumes,
            Option<List<string>> filter,
            DockerClient client,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            SystemPruneResponse response = await client.System
                .PruneSystemAsync(
                    new SystemPruneParameters
                    {
                        All = parseResult.GetValue(all) ? true : null,
                        Volumes = parseResult.GetValue(volumes) ? true : null,
                        Filters = ParseFilters(parseResult.GetValue(filter)),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            WriteSystemPrune(console, response);
            return 0;
        }

        private static Command BuilderPruneCommand()
        {
            Command command = new("prune", "Remove build cache");
            Option<bool> force = ForceOption();
            Option<bool> all = AllOption(
                "Remove all unused build cache, not just dangling ones.");
            Option<long?> keepStorage = new("--keep-storage")
            {
                Description = "Amount of disk space to keep for cache, in bytes.",
            };
            Option<List<string>> filter = FilterOption(
                "Provide filter values (e.g. \"until=24h\").");
            command.Options.Add(force);
            command.Options.Add(all);
            command.Options.Add(keepStorage);
            command.Options.Add(filter);
            Handle(
                command,
                force,
                parseResult => BuilderWarning(parseResult.GetValue(all)),
                (parseResult, client, console, cancellationToken) =>
                    PruneBuildCacheAsync(
                        parseResult,
                        all,
                        keepStorage,
                        filter,
                        client,
                        console,
                        cancellationToken));
            return command;
        }

        private static async Task<int> PruneBuildCacheAsync(
            ParseResult parseResult,
            Option<bool> all,
            Option<long?> keepStorage,
            Option<List<string>> filter,
            DockerClient client,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            BuilderPruneResponse response = await client.System
                .PruneBuildCacheAsync(
                    new BuilderPruneParameters
                    {
                        All = parseResult.GetValue(all),
                        KeepStorage = parseResult.GetValue(keepStorage),
                        Filters = ParseFilters(parseResult.GetValue(filter)),
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            WriteBuilderPrune(console, response);
            return 0;
        }

        private static void Handle(
            Command command,
            Option<bool> force,
            Func<ParseResult, string> warning,
            Func<ParseResult, DockerClient, CliConsole, CancellationToken, Task<int>> action)
        {
            command.SetAction(
                async (ParseResult parseResult, CancellationToken cancellationToken) =>
                {
                    CliInvocation.Apply(parseResult);
                    CliConsole console = ConsoleFor(parseResult);
                    try
                    {
                        string warningText = warning(parseResult);
                        if (!parseResult.GetValue(force))
                        {
                            if (!console.Interactive)
                                return RefuseUnforced(console.Out, warningText);

                            if (!Accepted(console, warningText))
                                return 1;
                        }

                        using DockerClient client = DockerClients.Create(
                            ReadEndpoint(parseResult, "--host"),
                            ReadEndpoint(parseResult, "--context"));
                        return await action(
                            parseResult,
                            client,
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        console.Error(CliFailures.Describe(exception));
                        return 1;
                    }
                });
        }

        private static bool Accepted(CliConsole console, string warning)
        {
            console.Out.Write(Confirmation(warning));
            console.Out.Write(' ');
            string? answer = System.Console.ReadLine();
            return string.Equals(
                answer?.Trim(),
                "y",
                StringComparison.OrdinalIgnoreCase);
        }

        private static string ContainerWarning()
        {
            return "WARNING! This will remove all stopped containers.\n"
                + "Are you sure you want to continue?";
        }

        private static string ImageWarning(bool all)
        {
            if (all)
            {
                return "WARNING! This will remove all images without at least "
                    + "one container associated to them.\n"
                    + "Are you sure you want to continue?";
            }

            return "WARNING! This will remove all dangling images.\n"
                + "Are you sure you want to continue?";
        }

        private static string NetworkWarning()
        {
            return "WARNING! This will remove all custom networks not used by "
                + "at least one container.\n"
                + "Are you sure you want to continue?";
        }

        private static string VolumeWarning()
        {
            return "WARNING! This will remove anonymous local volumes not used "
                + "by at least one container.\n"
                + "Are you sure you want to continue?";
        }

        private static string BuilderWarning(bool all)
        {
            if (all)
            {
                return "WARNING! This will remove all build cache. "
                    + "Are you sure you want to continue?";
            }

            return "WARNING! This will remove all dangling build cache. "
                + "Are you sure you want to continue?";
        }

        private static bool HasUntil(
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters)
        {
            if (filters is null)
                return false;

            return filters.ContainsKey("until");
        }

        private static List<string> ListedFilters(
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters)
        {
            List<string> listed = [];
            if (filters is null)
                return listed;

            string[] names = ["label", "label!", "until"];
            foreach (string name in names)
            {
                if (!filters.TryGetValue(name, out IReadOnlyList<string>? values))
                    continue;

                foreach (string value in values)
                    listed.Add(name + "=" + value);
            }

            listed.Sort(StringComparer.Ordinal);
            return listed;
        }

        private static void WriteIds(
            CliConsole console,
            string heading,
            IReadOnlyList<string>? ids)
        {
            if (ids is null || ids.Count == 0)
                return;

            console.WriteLine(heading);
            foreach (string id in ids)
            {
                if (!string.IsNullOrEmpty(id))
                    console.WriteLine(id);
            }

            console.Out.WriteLine();
        }

        private static void WriteImageDeletions(
            CliConsole console,
            IReadOnlyList<ImageDeleteResponse>? images)
        {
            if (images is null || images.Count == 0)
                return;

            console.WriteLine("Deleted Images:");
            foreach (ImageDeleteResponse image in images)
            {
                if (!string.IsNullOrEmpty(image.Untagged))
                    console.WriteLine("untagged: " + image.Untagged);

                if (!string.IsNullOrEmpty(image.Deleted))
                    console.WriteLine("deleted: " + image.Deleted);
            }

            console.Out.WriteLine();
        }

        private static void WriteReclaimed(CliConsole console, long bytes)
        {
            console.WriteLine(
                "Total reclaimed space: " + DockerCliText.HumanSize(bytes));
        }

        private static Dictionary<string, List<string>> Copy(
            IReadOnlyDictionary<string, IReadOnlyList<string>>? filters)
        {
            Dictionary<string, List<string>> copy = new(StringComparer.Ordinal);
            if (filters is null)
                return copy;

            foreach ((string key, IReadOnlyList<string> values) in filters)
                copy[key] = [.. values];

            return copy;
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> Freeze(
            Dictionary<string, List<string>> filters)
        {
            return filters.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<string>)pair.Value,
                StringComparer.Ordinal);
        }

        private static string? ReadEndpoint(ParseResult parseResult, string name)
        {
            string bare = name.TrimStart('-');
            CommandResult? current = parseResult.CommandResult;
            while (current is not null)
            {
                foreach (Option option in current.Command.Options)
                {
                    if (option is not Option<string?> typed)
                        continue;

                    if (!Matches(typed, name, bare))
                        continue;

                    return parseResult.GetValue(typed);
                }

                current = current.Parent as CommandResult;
            }

            return null;
        }

        private static bool Matches(Option option, string name, string bare)
        {
            if (string.Equals(option.Name, name, StringComparison.Ordinal))
                return true;

            if (string.Equals(option.Name, bare, StringComparison.Ordinal))
                return true;

            foreach (string alias in option.Aliases)
            {
                if (string.Equals(alias, name, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static CliConsole ConsoleFor(ParseResult parseResult)
        {
            InvocationConfiguration configuration =
                parseResult.InvocationConfiguration;
            return CliConsole.Create(configuration.Output, configuration.Error);
        }

        private static Option<bool> ForceOption()
        {
            return new Option<bool>("--force", "-f")
            {
                Description = "Do not prompt for confirmation.",
            };
        }

        private static Option<bool> AllOption(string description)
        {
            return new Option<bool>("--all", "-a")
            {
                Description = description,
            };
        }

        private static Option<List<string>> FilterOption(string description)
        {
            return new Option<List<string>>("--filter")
            {
                Description = description,
                Arity = ArgumentArity.OneOrMore,
            };
        }

        private static Option<string?> HostOption()
        {
            return new Option<string?>("--host", "-H")
            {
                Description = "Daemon socket to connect to.",
            };
        }

        private static Option<string?> ContextOption()
        {
            return new Option<string?>("--context")
            {
                Description = "Docker context name.",
            };
        }

        private static Command? Find(Command parent, string name)
        {
            foreach (Command command in parent.Subcommands)
            {
                if (string.Equals(command.Name, name, StringComparison.Ordinal))
                    return command;
            }

            return null;
        }
    }
}
