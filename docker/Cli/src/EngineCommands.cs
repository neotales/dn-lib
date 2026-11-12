using System.CommandLine;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

using Neotales.Docker.Cli.Console;
using Neotales.Docker.Cli.Exec;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Engine commands for the ndocker test harness.
    /// </summary>
    public static class EngineCommands
    {
        /// <summary>
        /// Adds the Engine commands to <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            root.Subcommands.Add(VersionCommand());
            root.Subcommands.Add(InfoCommand());
            root.Subcommands.Add(PingCommand());
            root.Subcommands.Add(PsCommand());
            root.Subcommands.Add(ImagesCommand());
            root.Subcommands.Add(PullCommand());
            root.Subcommands.Add(ExecCommand());
            root.Subcommands.Add(InspectCommand());
        }

        private static Command VersionCommand()
        {
            Command command = new(
                "version",
                "Print the ndocker and daemon versions.");
            Handle(
                command,
                (_, host, context, cancellationToken) =>
                    PrintVersionAsync(host, context, cancellationToken));
            return command;
        }

#pragma warning disable SA1202
        /// <summary>
        /// Builds the <c>info</c> command.
        /// </summary>
        /// <returns>A command that has not contacted the daemon.</returns>
        /// <remarks>
        /// Internal rather than private because <c>DockerAliases</c> registers the
        /// same handler under <c>system info</c>, and a second construction of the
        /// command tree is how the two spellings would drift apart.
        /// </remarks>
        internal static Command InfoCommand()
        {
            Command command = new(
                "info",
                "Print daemon system information.");
            Handle(
                command,
                (_, host, context, cancellationToken) =>
                    PrintInfoAsync(host, context, cancellationToken));
            return command;
        }
#pragma warning restore SA1202

        private static Command PingCommand()
        {
            Command command = new(
                "ping",
                "Check that the daemon responds.");
            Handle(
                command,
                (_, host, context, cancellationToken) =>
                    PingAsync(host, context, cancellationToken));
            return command;
        }

        private static Command PsCommand()
        {
            return ContainerListCommand("ps");
        }

#pragma warning disable SA1202
        /// <summary>
        /// Builds a container listing command under the given name.
        /// </summary>
        /// <param name="name">
        /// The command name, which is <c>ps</c> at the root and <c>ls</c> under
        /// <c>container</c>.
        /// </param>
        /// <returns>A command that has not contacted the daemon.</returns>
        internal static Command ContainerListCommand(string name)
        {
            Command command = new(name, "List containers.");
            Option<bool> all = new("--all", "-a")
            {
                Description = "Show all containers.",
            };
            command.Options.Add(all);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ListContainersAsync(
                        host,
                        context,
                        parseResult.GetValue(all),
                        cancellationToken));
            return command;
        }
#pragma warning restore SA1202

        private static Command ImagesCommand()
        {
            return ImageListCommand("images");
        }

#pragma warning disable SA1202
        /// <summary>
        /// Builds an image listing command under the given name.
        /// </summary>
        /// <param name="name">
        /// The command name, which is <c>images</c> at the root and <c>ls</c> under
        /// <c>image</c>.
        /// </param>
        /// <returns>A command that has not contacted the daemon.</returns>
        internal static Command ImageListCommand(string name)
        {
            Command command = new(name, "List images.");
            Handle(
                command,
                (_, host, context, cancellationToken) =>
                    ListImagesAsync(host, context, cancellationToken));
            return command;
        }
#pragma warning restore SA1202

        private static Command PullCommand()
        {
            Command command = new("pull", "Pull an image.");
            Argument<string> image = new("image")
            {
                Description = "Image to pull.",
            };
            command.Arguments.Add(image);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    PullAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(image),
                        cancellationToken));
            return command;
        }

        private static void Handle(
            Command command,
            Func<ParseResult, string?, string?, CancellationToken, Task<int>> action)
        {
            Option<string?> host = CreateHostOption();
            Option<string?> context = CreateContextOption();
            command.Options.Add(host);
            command.Options.Add(context);
            command.SetAction(
                async (ParseResult parseResult, CancellationToken cancellationToken) =>
                {
                    CliInvocation.Apply(parseResult);
                    return await action(
                        parseResult,
                        parseResult.GetValue(host),
                        parseResult.GetValue(context),
                        cancellationToken).ConfigureAwait(false);
                });
        }

        private static async Task<int> PrintVersionAsync(
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            WriteClientVersion(console, context);
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    DockerVersionResponse version = await client.System
                        .GetVersionAsync(token)
                        .ConfigureAwait(false);
                    WriteServerVersion(console, version);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static Task<int> PrintInfoAsync(
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    DockerSystemInfoResponse info = await client.System
                        .GetSystemInfoAsync(token)
                        .ConfigureAwait(false);
                    WriteInfo(console, info, context);
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> PingAsync(
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.System.PingAsync(token).ConfigureAwait(false);
                    console.WriteLine("ok");
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> ListContainersAsync(
            string? host,
            string? context,
            bool all,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainersListParameters parameters = new()
                    {
                        All = all,
                    };
                    IList<ContainerListResponse> containers = await client
                        .Containers
                        .ListContainersAsync(parameters, token)
                        .ConfigureAwait(false);
                    WriteContainers(console, containers);
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> ListImagesAsync(
            string? host,
            string? context,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<ImagesListResponse> images = await client.Images
                        .ListImagesAsync(new ImagesListParameters(), token)
                        .ConfigureAwait(false);
                    WriteImages(console, images);
                    return 0;
                },
                cancellationToken);
        }

        private static Task<int> PullAsync(
            string? host,
            string? context,
            string image,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            ConsoleProgressBar bar = new(console);
            return RunAsync(
                console,
                host,
                context,
                (client, token) =>
                    PullCoreAsync(console, bar, client, image, token),
                cancellationToken);
        }

        private static async Task<int> PullCoreAsync(
            CliConsole console,
            ConsoleProgressBar bar,
            DockerClient client,
            string image,
            CancellationToken cancellationToken)
        {
            PreparedImage prepared = ImageNames.PreparePull(image);
            if (prepared.UsedDefaultTag)
                console.WriteError("Using default tag: latest");

            ImagePullParameters parameters = new()
            {
                FromImage = prepared.FromImage,
                Tag = prepared.Tag,
            };
            string operationId = Guid.NewGuid().ToString("N");
            await foreach (ImagePullResponse response in client.Images
                .PullImageAsync(parameters, cancellationToken)
                .ConfigureAwait(false))
            {
                DockerProgressUpdate update = DockerProgressUpdate.FromImage(
                    operationId,
                    "pull",
                    image,
                    response);
                if (update.State == DockerProgressState.Failed)
                {
                    bar.Stop();
                    console.Error(FailureText(update));
                    return 1;
                }

                bar.Report(
                    image,
                    ProgressText.Fraction(update.Detail, update.Message),
                    PullDetail(update));
            }

            bar.Complete(image);
            return 0;
        }

        private static async Task<int> RunAsync(
            CliConsole console,
            string? host,
            string? context,
            Func<DockerClient, CancellationToken, Task<int>> action,
            CancellationToken cancellationToken)
        {
            try
            {
                using DockerClient client = DockerClients.Create(host, context);
                return await action(client, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                console.Error(FailureText(exception));
                return 1;
            }
        }

        private static void WriteClientVersion(CliConsole console, string? context)
        {
            console.WriteLine("Client:");
            console.WriteLine(" Version:    " + ReadAssemblyVersion());
            console.WriteLine(" OS/Arch:    " + ClientPlatform());
            console.WriteLine(" Context:    " + ContextName(context));
            console.Out.WriteLine();
        }

        private static void WriteServerVersion(
            CliConsole console,
            DockerVersionResponse version)
        {
            console.WriteLine("Server:");
            DockerVersionComponent? engine = version.Components.FirstOrDefault(
                component => string.Equals(
                    component.Name,
                    "Engine",
                    StringComparison.OrdinalIgnoreCase));
            if (engine is null)
            {
                WriteEngineVersion(console, version, null);
            }
            else
            {
                WriteEngineVersion(console, version, engine);
                foreach (DockerVersionComponent component in version.Components)
                {
                    if (string.Equals(
                        component.Name,
                        "Engine",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    console.WriteLine(" " + component.Name + ":");
                    WritePair(console, "  Version:", component.Version);
                    WritePair(
                        console,
                        "  GitCommit:",
                        Detail(component.Details, "GitCommit"));
                }
            }
        }

        private static void WriteEngineVersion(
            CliConsole console,
            DockerVersionResponse version,
            DockerVersionComponent? engine)
        {
            JsonElement details = engine?.Details ?? default;
            console.WriteLine(" Engine:");
            WritePair(console, "  Version:", engine?.Version ?? version.Version);
            string api = First(
                Detail(details, "ApiVersion"),
                version.ApiVersion);
            string minimum = First(
                Detail(details, "MinAPIVersion"),
                version.MinimumApiVersion);
            if (!string.IsNullOrEmpty(minimum))
                api += " (minimum version " + minimum + ")";

            WritePair(console, "  API version:", api);
            WritePair(
                console,
                "  Go version:",
                First(Detail(details, "GoVersion"), version.GoVersion));
            WritePair(
                console,
                "  Git commit:",
                First(Detail(details, "GitCommit"), version.GitCommit));
            string built = First(Detail(details, "BuildTime"), version.BuildTime);
            WritePair(console, "  Built:", Built(built));
            string platform = First(Detail(details, "Os"), version.OperatingSystem)
                + "/"
                + First(Detail(details, "Arch"), version.Architecture);
            WritePair(console, "  OS/Arch:", platform);
            WritePair(
                console,
                "  Experimental:",
                First(Detail(details, "Experimental"), "false"));
        }

        private static void WriteInfo(
            CliConsole console,
            DockerSystemInfoResponse info,
            string? context)
        {
            console.WriteLine("Client:");
            console.WriteLine(" Context:    " + ContextName(context));
            console.Out.WriteLine();
            console.WriteLine("Server:");
            WriteInfoLine(console, "Containers", Text(info.Containers));
            WriteInfoLine(console, " Running", Text(info.ContainersRunning));
            WriteInfoLine(console, " Paused", Text(info.ContainersPaused));
            WriteInfoLine(console, " Stopped", Text(info.ContainersStopped));
            WriteInfoLine(console, "Images", Text(info.Images));
            WriteInfoLine(console, "Server Version", info.ServerVersion);
            WriteInfoLine(console, "Storage Driver", info.Driver);
            WriteDriverStatus(console, info.DriverStatus);
            WriteInfoLine(console, "Logging Driver", info.LoggingDriver);
            WriteInfoLine(console, "Cgroup Driver", info.CgroupDriver);
            WriteInfoLine(console, "Cgroup Version", info.CgroupVersion);
            WritePlugins(console, info.Plugins);
            WriteInfoLine(
                console,
                "Swarm",
                info.Swarm?.LocalNodeState ?? string.Empty);
            WriteInfoLine(console, "Runtimes", RuntimeNames(info.Runtimes));
            WriteInfoLine(console, "Default Runtime", info.DefaultRuntime);
            WriteInfoLine(console, "Init Binary", info.InitBinary);
            WriteSecurity(console, info.SecurityOptions);
            WriteInfoLine(console, "Kernel Version", info.KernelVersion);
            WriteInfoLine(console, "Operating System", info.OperatingSystem);
            WriteInfoLine(console, "OSType", info.OsType);
            WriteInfoLine(console, "Architecture", info.Architecture);
            WriteInfoLine(console, "CPUs", Text(info.CpuCount));
            WriteInfoLine(
                console,
                "Total Memory",
                DockerCliText.BinarySize(info.MemoryTotal));
            WriteInfoLine(console, "Name", info.Name);
            WriteInfoLine(console, "ID", info.Id);
            WriteInfoLine(console, "Docker Root Dir", info.DockerRootDirectory);
            WriteInfoLine(console, "Debug Mode", info.Debug ? "true" : "false");
            WriteInfoLine(
                console,
                "Experimental",
                info.ExperimentalBuild ? "true" : "false");
            WriteRegistries(console, info.RegistryConfig);
            WriteInfoLine(
                console,
                "Live Restore Enabled",
                info.LiveRestoreEnabled ? "true" : "false");
        }

        private static void WriteContainers(
            CliConsole console,
            IList<ContainerListResponse> containers)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<string[]> rows = new(containers.Count);
            foreach (ContainerListResponse container in containers)
                rows.Add(DockerCliText.ContainerCells(container, now));

            DockerCliText.WriteTable(
                console,
                [
                    "CONTAINER ID",
                    "IMAGE",
                    "COMMAND",
                    "CREATED",
                    "STATUS",
                    "PORTS",
                    "NAMES",
                ],
                rows);
        }

        private static void WriteImages(
            CliConsole console,
            IList<ImagesListResponse> images)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<string[]> rows = new();
            foreach (ImagesListResponse image in images)
                rows.AddRange(DockerCliText.ImageRows(image, now));

            DockerCliText.WriteTable(
                console,
                ["REPOSITORY", "TAG", "IMAGE ID", "CREATED", "SIZE"],
                rows);
        }

        private static string PullDetail(DockerProgressUpdate update)
        {
            StringBuilder detail = new();
            AppendDetail(detail, update.ItemId);
            AppendDetail(detail, update.Message);
            AppendDetail(detail, update.Detail);
            return detail.ToString();
        }

        private static void AppendDetail(StringBuilder detail, string? value)
        {
            if (string.IsNullOrEmpty(value))
                return;

            if (detail.Length > 0)
                detail.Append(' ');

            detail.Append(value);
        }

        private static string FailureText(DockerProgressUpdate update)
        {
            if (string.IsNullOrWhiteSpace(update.Error))
                return "Image pull failed.";

            return update.Error;
        }

        private static string FailureText(Exception exception)
            => CliFailures.Describe(exception);

        private static string ReadAssemblyVersion()
        {
            Version? version = typeof(EngineCommands).Assembly.GetName().Version;
            if (version is null)
                return "0.0.0";

            return version.ToString();
        }

        private static string Text(long value)
            => value.ToString(CultureInfo.InvariantCulture);

        private static Command ExecCommand()
        {
            Command command = new(
                "exec",
                "Run a command in a container. -it attaches an interactive TTY.");
            Option<bool> interactive = new("--interactive", "-i")
            {
                Description = "Attach standard input.",
            };
            Option<bool> tty = new("--tty", "-t")
            {
                Description = "Allocate a TTY. With --interactive, the local terminal is raw.",
            };
            Option<string?> user = new("--user", "-u")
            {
                Description = "User to run as.",
            };
            Option<string?> workdir = new("--workdir", "-w")
            {
                Description = "Working directory inside the container.",
            };
            Argument<string> container = new("container")
            {
                Description = "Container name or ID.",
            };
            Argument<string[]> argv = new("command")
            {
                Description = "Command and arguments.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            command.Options.Add(interactive);
            command.Options.Add(tty);
            command.Options.Add(user);
            command.Options.Add(workdir);
            command.Arguments.Add(container);
            command.Arguments.Add(argv);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ExecAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetValue(argv) ?? [],
                        parseResult.GetValue(interactive),
                        parseResult.GetValue(tty),
                        parseResult.GetValue(user),
                        parseResult.GetValue(workdir),
                        cancellationToken));
            return command;
        }

        private static Command InspectCommand()
        {
            Command command = new(
                "inspect",
                "Print JSON for a container, image, or task.");
            command.Subcommands.Add(InspectContainerCommand());
            command.Subcommands.Add(InspectImageCommand());
            command.Subcommands.Add(InspectTaskCommand());
            return command;
        }

        private static Command InspectContainerCommand()
        {
            Command command = new("container", "Print container JSON.");
            Argument<string> container = new("container")
            {
                Description = "Container name or ID.",
            };
            command.Arguments.Add(container);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    InspectContainerAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        cancellationToken));
            return command;
        }

        private static Command InspectImageCommand()
        {
            Command command = new("image", "Print image JSON.");
            Argument<string> image = new("image")
            {
                Description = "Image name or ID.",
            };
            command.Arguments.Add(image);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    InspectImageAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(image),
                        cancellationToken));
            return command;
        }

        private static Command InspectTaskCommand()
        {
            Command command = new("task", "Print Swarm task JSON.");
            Argument<string> task = new("task")
            {
                Description = "Swarm task ID.",
            };
            command.Arguments.Add(task);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    InspectTaskAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(task),
                        cancellationToken));
            return command;
        }

        private static Task<int> ExecAsync(
            string? host,
            string? context,
            string container,
            string[] command,
            bool interactive,
            bool tty,
            string? user,
            string? workingDirectory,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                (client, token) => ExecSessions.RunAsync(
                    client,
                    container,
                    command,
                    interactive,
                    tty,
                    user,
                    workingDirectory,
                    token),
                cancellationToken);
        }

        private static Task<int> InspectContainerAsync(
            string? host,
            string? context,
            string container,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        container,
                        DockerInspectObjectType.Container,
                        token).ConfigureAwait(false);
                },
                cancellationToken);
        }

        private static Task<int> InspectImageAsync(
            string? host,
            string? context,
            string image,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        image,
                        DockerInspectObjectType.Image,
                        token).ConfigureAwait(false);
                },
                cancellationToken);
        }

        private static Task<int> InspectTaskAsync(
            string? host,
            string? context,
            string task,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await WriteDaemonInspectAsync(
                        client,
                        console,
                        task,
                        DockerInspectObjectType.Task,
                        token).ConfigureAwait(false);
                },
                cancellationToken);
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

        private static void WriteInfoLine(
            CliConsole console,
            string name,
            string value)
        {
            if (string.IsNullOrEmpty(value))
                return;

            console.WriteLine(" " + name + ": " + value);
        }

        private static void WritePair(CliConsole console, string name, string? value)
        {
            if (string.IsNullOrEmpty(value))
                return;

            console.WriteLine(name.PadRight(16) + value);
        }

        private static void WriteDriverStatus(CliConsole console, JsonElement status)
        {
            if (status.ValueKind != JsonValueKind.Array)
                return;

            foreach (JsonElement pair in status.EnumerateArray())
            {
                if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2)
                    continue;

                string name = pair[0].GetString() ?? string.Empty;
                string value = pair[1].GetString() ?? string.Empty;
                if (name.Length > 0)
                    console.WriteLine("  " + name + ": " + value);
            }
        }

        private static void WritePlugins(CliConsole console, JsonElement plugins)
        {
            if (plugins.ValueKind != JsonValueKind.Object)
                return;

            bool header = false;
            foreach (JsonProperty property in plugins.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Array)
                    continue;

                List<string> names = [];
                foreach (JsonElement item in property.Value.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String
                        && item.GetString() is string name
                        && name.Length > 0)
                    {
                        names.Add(name);
                    }
                }

                if (names.Count == 0)
                    continue;

                if (!header)
                {
                    console.WriteLine(" Plugins:");
                    header = true;
                }

                console.WriteLine(
                    "  " + property.Name + ": " + string.Join(' ', names));
            }
        }

        private static void WriteSecurity(
            CliConsole console,
            IReadOnlyList<string> options)
        {
            if (options.Count == 0)
                return;

            console.WriteLine(" Security Options:");
            foreach (string option in options)
            {
                string[] parts = option.Split(',', StringSplitOptions.RemoveEmptyEntries);
                string name = parts[0];
                const string prefix = "name=";
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                    name = name[prefix.Length..];

                console.WriteLine("  " + name);
                for (int index = 1; index < parts.Length; index++)
                {
                    int split = parts[index].IndexOf('=');
                    if (split <= 0)
                    {
                        console.WriteLine("   " + parts[index]);
                        continue;
                    }

                    string label = parts[index][..split];
                    if (label.Length > 0)
                        label = char.ToUpperInvariant(label[0]) + label[1..];

                    console.WriteLine("   " + label + ": " + parts[index][(split + 1)..]);
                }
            }
        }

        private static void WriteRegistries(CliConsole console, JsonElement registry)
        {
            if (registry.ValueKind != JsonValueKind.Object
                || !registry.TryGetProperty(
                    "InsecureRegistryCIDRs",
                    out JsonElement ranges)
                || ranges.ValueKind != JsonValueKind.Array
                || ranges.GetArrayLength() == 0)
            {
                return;
            }

            console.WriteLine(" Insecure Registries:");
            foreach (JsonElement range in ranges.EnumerateArray())
            {
                if (range.ValueKind == JsonValueKind.String)
                    console.WriteLine("  " + range.GetString());
            }
        }

        private static string RuntimeNames(JsonElement runtimes)
        {
            if (runtimes.ValueKind != JsonValueKind.Object)
                return string.Empty;

            return string.Join(
                ' ',
                runtimes.EnumerateObject().Select(property => property.Name));
        }

        private static string ContextName(string? context)
        {
            if (!string.IsNullOrWhiteSpace(context))
                return context;

            return DockerContextResolver.Resolve(
                new DockerContextResolverOptions()).ContextName ?? "default";
        }

        private static string ClientPlatform()
        {
            string operatingSystem = OperatingSystem.IsWindows()
                ? "windows"
                : OperatingSystem.IsMacOS()
                    ? "darwin"
                    : "linux";
            string architecture = RuntimeInformation.OSArchitecture switch
            {
                Architecture.X64 => "amd64",
                Architecture.Arm64 => "arm64",
                Architecture.X86 => "386",
                Architecture.Arm => "arm",
                _ => RuntimeInformation.OSArchitecture.ToString()
                    .ToLowerInvariant(),
            };
            return operatingSystem + "/" + architecture;
        }

        private static string Detail(JsonElement details, string name)
        {
            if (details.ValueKind != JsonValueKind.Object
                || !details.TryGetProperty(name, out JsonElement value))
            {
                return string.Empty;
            }

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? string.Empty,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => value.ToString(),
            };
        }

        private static string First(string preferred, string? fallback)
        {
            if (!string.IsNullOrEmpty(preferred))
                return preferred;

            return fallback ?? string.Empty;
        }

        private static string Built(string value)
        {
            if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out DateTimeOffset stamp))
            {
                return value;
            }

            DateTimeOffset utc = stamp.ToUniversalTime();
            string day = utc.Day < 10
                ? " " + utc.Day.ToString(CultureInfo.InvariantCulture)
                : utc.Day.ToString(CultureInfo.InvariantCulture);
            return utc.ToString("ddd MMM ", CultureInfo.InvariantCulture)
                + day
                + utc.ToString(" HH:mm:ss yyyy", CultureInfo.InvariantCulture);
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
    }
}
