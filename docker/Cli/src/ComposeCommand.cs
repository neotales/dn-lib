using System.Buffers;
using System.CommandLine;
using System.Formats.Tar;
using System.Globalization;
using System.Text;

using Neotales.Docker.Cli.Compose;
using Neotales.Docker.Cli.Console;
using Neotales.Docker.Cli.Exec;
using Neotales.Docker.Compose;
using Neotales.GoTemplate;
using Neotales.Oci.Distribution;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Compose commands for the ndocker Engine API client.
    /// </summary>
    public static class ComposeCommand
    {
        private const int MaxPendingLogLineLength = 16 * 1024;

        /// <summary>
        /// Creates the <c>compose</c> command.
        /// </summary>
        /// <returns>
        /// The compose command. Compose-wide flags are parsed on this command,
        /// so they belong before the subcommand:
        /// <c>ndocker compose --sprig config</c>.
        /// </returns>
        public static Command Create()
        {
            ComposeFlags flags = ComposeFlags.Create();
            string description =
                "Run a Compose project through the Engine API. "
                + "Place compose-wide flags before the subcommand.";
            Command command = new("compose", description);
            flags.AddTo(command);
            command.Subcommands.Add(ConfigCommand(flags));
            command.Subcommands.Add(MergeCommand(flags));
            command.Subcommands.Add(UpCommand(flags));
            command.Subcommands.Add(DownCommand(flags));
            command.Subcommands.Add(PsCommand(flags));
            command.Subcommands.Add(LogsCommand(flags));
            command.Subcommands.Add(PullCommand(flags));
            command.Subcommands.Add(ExecCommand(flags));
            command.Subcommands.Add(RunCommand(flags));
            command.Subcommands.Add(AttachCommand(flags));
            command.Subcommands.Add(CommitCommand(flags));
            command.Subcommands.Add(CopyCommand(flags));
            command.Subcommands.Add(CreateCommand(flags));
            command.Subcommands.Add(EventsCommand(flags));
            command.Subcommands.Add(ExportCommand(flags));
            command.Subcommands.Add(ImagesCommand(flags));
            command.Subcommands.Add(KillCommand(flags));
            command.Subcommands.Add(ListCommand(flags));
            command.Subcommands.Add(PauseCommand(flags));
            command.Subcommands.Add(PortCommand(flags));
            command.Subcommands.Add(PublishCommand(flags));
            command.Subcommands.Add(PushCommand(flags));
            command.Subcommands.Add(RestartCommand(flags));
            command.Subcommands.Add(RemoveCommand(flags));
            command.Subcommands.Add(ScaleCommand(flags));
            command.Subcommands.Add(StartCommand(flags));
            command.Subcommands.Add(StatsCommand(flags));
            command.Subcommands.Add(StopCommand(flags));
            command.Subcommands.Add(TopCommand(flags));
            command.Subcommands.Add(UnpauseCommand(flags));
            command.Subcommands.Add(VersionCommand(flags));
            command.Subcommands.Add(VolumesCommand(flags));
            command.Subcommands.Add(WaitCommand(flags));
            command.Subcommands.Add(WatchCommand(flags));
            return command;
        }

        private static Command ConfigCommand(ComposeFlags flags)
        {
            Command command = new(
                "config",
                "Print the resolved Compose file.");
            Option<string> format = new("--format")
            {
                Description = "Output format: yaml or json.",
                DefaultValueFactory = _ => "yaml",
            };
            format.AcceptOnlyFromAmong("yaml", "json");
            Option<bool> stack = new("--stack")
            {
                Description = "Render the Swarm stack document.",
            };
            command.Options.Add(format);
            command.Options.Add(stack);
            Handle(
                command,
                (parseResult, console, _) =>
                {
                    string text = RenderConfig(
                        Bind(parseResult, flags),
                        parseResult.GetValue(format),
                        parseResult.GetValue(stack));
                    WriteText(console, text);
                    return Task.FromResult(0);
                });
            return command;
        }

        private static Command MergeCommand(ComposeFlags flags)
        {
            Command command = new(
                "merge",
                "Render the merged Compose YAML, optionally writing it to a file.");
            Option<string> format = new("--format")
            {
                Description = "Output format: yaml or json.",
                DefaultValueFactory = _ => "yaml",
            };
            format.AcceptOnlyFromAmong("yaml", "json");
            Option<string?> output = new("--output", "-o")
            {
                Description = "Write merged output to this file instead of stdout.",
            };
            command.Options.Add(format);
            command.Options.Add(output);
            Handle(
                command,
                (parseResult, console, _) =>
                {
                    string text = RenderConfig(
                        Bind(parseResult, flags),
                        parseResult.GetValue(format),
                        stack: false);
                    string? destination = parseResult.GetValue(output);
                    if (destination is null)
                        WriteText(console, text);
                    else
                        File.WriteAllText(destination, text);
                    return Task.FromResult(0);
                });
            return command;
        }

        private static Command UpCommand(ComposeFlags flags)
        {
            Command command = new(
                "up",
                "Create and start the project.");
            Option<bool> detach = new("--detach")
            {
                Description = "Return after creating and starting the project.",
            };
            command.Options.Add(detach);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    bool detached = parseResult.GetValue(detach);
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    using ConsoleSpinner spinner = new(console, "creating");
                    await spinner.RunAsync(
                        token => app.ApplyAsync(token),
                        "created",
                        cancellationToken).ConfigureAwait(false);
                    if (!detached)
                    {
                        ContainerLogsParameters parameters = new()
                        {
                            Follow = true,
                            StandardOutput = true,
                            StandardError = true,
                        };
                        await WriteLogsAsync(
                            app.GetLogsAsync(
                                parameters: parameters,
                                cancellationToken: cancellationToken),
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }

                    return 0;
                });
            return command;
        }

        private static Command DownCommand(ComposeFlags flags)
        {
            Command command = new(
                "down",
                "Stop and remove the project.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    using ConsoleSpinner spinner = new(console, "removing");
                    await spinner.RunAsync(
                        token => app.DownAsync(token),
                        "removed",
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PsCommand(ComposeFlags flags)
        {
            Command command = new("ps", "List project containers.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    IReadOnlyList<ContainerListResponse> containers =
                        await app.PsAsync(cancellationToken: cancellationToken)
                            .ConfigureAwait(false);
                    WriteComposePs(console, containers);
                    return 0;
                });
            return command;
        }

        private static Command LogsCommand(ComposeFlags flags)
        {
            Command command = new("logs", "Print service logs.");
            Argument<string> service = new("service")
            {
                Description = "Service to read. Omit to read every service.",
                Arity = ArgumentArity.ZeroOrOne,
            };
            Option<bool> follow = new("--follow", "-f")
            {
                Description = "Follow log output.",
            };
            Option<int?> tail = new("--tail")
            {
                Description = "Number of lines to show from the end of the logs.",
            };
            command.Arguments.Add(service);
            command.Options.Add(follow);
            command.Options.Add(tail);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ContainerLogsParameters parameters = new()
                    {
                        Follow = parseResult.GetValue(follow),
                        Tail = parseResult.GetValue(tail),
                        StandardOutput = true,
                        StandardError = true,
                    };
                    string? selected = parseResult.GetValue(service);
                    if (string.IsNullOrWhiteSpace(selected))
                    {
                        await WriteLogsAsync(
                            app.GetLogsAsync(
                                parameters: parameters,
                                cancellationToken: cancellationToken),
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        ComposeServiceSelection selection = new(
                            [selected]);
                        await WriteLogsAsync(
                            app.GetLogsAsync(
                                selection,
                                parameters,
                                cancellationToken),
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }

                    return 0;
                });
            return command;
        }

        private static Command PullCommand(ComposeFlags flags)
        {
            Command command = new("pull", "Pull service images.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ConsoleProgressBar bar = new(console);
                    await foreach (DockerProgressUpdate update in app
                        .PullProgressAsync(cancellationToken)
                        .ConfigureAwait(false))
                    {
                        if (update.State == DockerProgressState.Failed)
                        {
                            bar.Stop();
                            console.Error(string.IsNullOrWhiteSpace(update.Error)
                                ? "Image pull failed."
                                : update.Error);
                            return 1;
                        }

                        bar.Report(
                            ProgressLabel(update),
                            ProgressText.Fraction(update.Detail, update.Message),
                            update.Message);
                    }

                    bar.Complete("pull");
                    return 0;
                });
            return command;
        }

        private static Command ExecCommand(ComposeFlags flags)
        {
            string description =
                "Run a command in a service container. "
                + "-it attaches an interactive TTY.";
            Command command = new("exec", description);
            Option<bool> interactive = new("--interactive", "-i")
            {
                Description = "Attach standard input.",
            };
            Option<bool> tty = new("--tty", "-t")
            {
                Description = "Allocate a TTY.",
            };
            Option<string?> user = new("--user", "-u")
            {
                Description = "User to run as.",
            };
            Option<string?> workdir = new("--workdir", "-w")
            {
                Description = "Working directory inside the container.",
            };
            Argument<string> service = new("service")
            {
                Description = "Service to execute in.",
            };
            Argument<string[]> commandArgs = new("command")
            {
                Description = "Command and arguments.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            command.Options.Add(interactive);
            command.Options.Add(tty);
            command.Options.Add(user);
            command.Options.Add(workdir);
            command.Arguments.Add(service);
            command.Arguments.Add(commandArgs);
            Handle(
                command,
                async (parseResult, _, cancellationToken) =>
                {
                    string[] argv = parseResult.GetValue(commandArgs) ?? [];
                    if (argv.Length == 0)
                        throw new DockerConfigurationException("An exec command is required.");

                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    string container = await ComposeSessions.RequireContainerAsync(
                        app,
                        parseResult.GetRequiredValue(service),
                        cancellationToken).ConfigureAwait(false);
                    return await ExecSessions.RunAsync(
                        client,
                        container,
                        argv,
                        interactive: parseResult.GetValue(interactive),
                        tty: parseResult.GetValue(tty),
                        user: parseResult.GetValue(user),
                        workingDirectory: parseResult.GetValue(workdir),
                        cancellationToken).ConfigureAwait(false);
                });
            return command;
        }

        private static Command RunCommand(ComposeFlags flags)
        {
            Command command = new(
                "run",
                "Run a one-off command for a service.");
            Option<bool> detach = new("--detach")
            {
                Description = "Leave the one-off container running.",
            };
            Argument<string> service = new("service")
            {
                Description = "Service to run.",
            };
            Argument<string[]> commandArgs = new("command")
            {
                Description = "Optional command and arguments.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            command.Options.Add(detach);
            command.Arguments.Add(service);
            command.Arguments.Add(commandArgs);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    string[] argv = parseResult.GetValue(commandArgs) ?? [];
                    ComposeRunOptions options = new()
                    {
                        Command = argv.Length == 0 ? null : argv,
                        Detach = parseResult.GetValue(detach),
                    };
                    ComposeRunResult result = await app.RunAsync(
                        parseResult.GetRequiredValue(service),
                        options,
                        cancellationToken).ConfigureAwait(false);
                    WriteRunResult(console, result);
                    return 0;
                });
            return command;
        }

        private static Command AttachCommand(ComposeFlags flags)
        {
            Command command = new(
                "attach",
                "Attach to a service container.");
            Argument<string> service = new("service")
            {
                Description = "Service whose container to attach to.",
            };
            Option<bool> noStdin = new("--no-stdin")
            {
                Description = "Do not attach standard input.",
            };
            Option<bool> logs = new("--logs")
            {
                Description = "Include previous output before attaching.",
            };
            Option<string?> detachKeys = new("--detach-keys")
            {
                Description = "Override the detach key sequence.",
            };
            command.Arguments.Add(service);
            command.Options.Add(noStdin);
            command.Options.Add(logs);
            command.Options.Add(detachKeys);
            Handle(
                command,
                async (parseResult, _, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ContainerAttachParameters parameters = new()
                    {
                        Stream = true,
                        StandardInput = !parseResult.GetValue(noStdin),
                        StandardOutput = true,
                        StandardError = true,
                        Logs = parseResult.GetValue(logs),
                        DetachKeys = parseResult.GetValue(detachKeys),
                    };
                    await using ComposeAttachedStream attached = await app.AttachAsync(
                        parseResult.GetRequiredValue(service),
                        parameters,
                        cancellationToken).ConfigureAwait(false);
                    Stream? input = parseResult.GetValue(noStdin)
                        ? null
                        : System.Console.OpenStandardInput();
                    await AttachedCopy.CopyAsync(
                        attached.Stream,
                        input,
                        System.Console.OpenStandardOutput(),
                        System.Console.OpenStandardError(),
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command CommitCommand(ComposeFlags flags)
        {
            Command command = new(
                "commit",
                "Create an image from a service container.");
            Option<bool> pause = new("--pause")
            {
                Description = "Pause the container while committing.",
            };
            Argument<string> service = new("service")
            {
                Description = "Service whose container to commit.",
            };
            Argument<string?> image = new("image")
            {
                Description = "Optional target image as repository[:tag].",
                Arity = ArgumentArity.ZeroOrOne,
            };
            command.Options.Add(pause);
            command.Arguments.Add(service);
            command.Arguments.Add(image);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    (string? repository, string? tag) = SplitImageTarget(
                        parseResult.GetValue(image));
                    ImageCommitParameters parameters = new()
                    {
                        Repository = repository,
                        Tag = tag,
                        Pause = parseResult.GetValue(pause),
                    };
                    ImageCommitResponse result = await app.CommitAsync(
                        parseResult.GetRequiredValue(service),
                        parameters,
                        cancellationToken).ConfigureAwait(false);
                    console.WriteLine(result.Id);
                    return 0;
                });
            return command;
        }

        private static Command CopyCommand(ComposeFlags flags)
        {
            Command command = new(
                "cp",
                "Copy files between a service container and the host.");
            Option<bool> noOverwrite = new(
                "--no-overwrite-dir-non-dir")
            {
                Description = "Do not replace a non-directory with a directory.",
            };
            Option<bool> copyUserAndGroup = new("--copy-uid-gid")
            {
                Description = "Preserve archive user and group values on extraction.",
            };
            Argument<string> source = new("source")
            {
                Description = "Host path, archive on '-', or SERVICE:PATH.",
            };
            Argument<string> destination = new("destination")
            {
                Description = "Host path, '-' for output, or SERVICE:PATH.",
            };
            command.Options.Add(noOverwrite);
            command.Options.Add(copyUserAndGroup);
            command.Arguments.Add(source);
            command.Arguments.Add(destination);
            Handle(
                command,
                async (parseResult, _, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    await CopyAsync(
                        app,
                        parseResult.GetRequiredValue(source),
                        parseResult.GetRequiredValue(destination),
                        new ContainerArchiveExtractParameters
                        {
                            AllowOverwriteDirectoryWithFile = parseResult.GetValue(noOverwrite)
                                ? true
                                : null,
                            CopyUserAndGroup = parseResult.GetValue(copyUserAndGroup)
                                ? true
                                : null,
                        },
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command CreateCommand(ComposeFlags flags)
        {
            Command command = new(
                "create",
                "Create project resources and containers without starting them.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    using ConsoleSpinner spinner = new(console, "creating");
                    await spinner.RunAsync(
                        token => app.CreateAsync(token),
                        "created",
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command EventsCommand(ComposeFlags flags)
        {
            Command command = new(
                "events",
                "Stream project events.");
            Option<string?> since = new("--since")
            {
                Description = "Show events after this Docker timestamp.",
            };
            Option<string?> until = new("--until")
            {
                Description = "Show events before this Docker timestamp.",
            };
            Option<string[]> filter = new("--filter")
            {
                Description = "Docker event filter as KEY=VALUE. Repeat as needed.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            command.Options.Add(since);
            command.Options.Add(until);
            command.Options.Add(filter);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    DockerEventsParameters parameters = new()
                    {
                        Since = parseResult.GetValue(since),
                        Until = parseResult.GetValue(until),
                        Filters = EventFilters(Values(parseResult, filter)),
                    };
                    await foreach (ComposeEvent frame in app.GetEventsAsync(
                        parameters,
                        cancellationToken).ConfigureAwait(false))
                    {
                        WriteEvent(console, frame);
                    }

                    return 0;
                });
            return command;
        }

        private static Command ExportCommand(ComposeFlags flags)
        {
            Command command = new(
                "export",
                "Export a service container filesystem as a tar stream.");
            Option<string?> output = new("--output", "-o")
            {
                Description = "Output file. Omit or use '-' to write to stdout.",
            };
            Argument<string> service = new("service")
            {
                Description = "Service whose container to export.",
            };
            command.Options.Add(output);
            command.Arguments.Add(service);
            Handle(
                command,
                async (parseResult, _, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    await using Stream export = await app.ExportAsync(
                        parseResult.GetRequiredValue(service),
                        cancellationToken).ConfigureAwait(false);
                    await WriteBinaryAsync(
                        export,
                        parseResult.GetValue(output),
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command ImagesCommand(ComposeFlags flags)
        {
            Command command = new("images", "List images used by services.");
            Argument<string[]> services = ServicesArgument("Services to list.");
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    IReadOnlyList<ContainerListResponse> containers = selection is null
                        ? await app.PsAsync(cancellationToken: cancellationToken)
                            .ConfigureAwait(false)
                        : await app.PsAsync(selection, cancellationToken).ConfigureAwait(false);
                    IList<ImagesListResponse> images = await ListProjectImagesAsync(
                        client,
                        containers,
                        cancellationToken).ConfigureAwait(false);
                    WriteComposeImages(console, containers, images);
                    return 0;
                });
            return command;
        }

        private static Command KillCommand(ComposeFlags flags)
        {
            Command command = new("kill", "Kill all project containers.");
            Option<string?> signal = new("--signal", "-s")
            {
                Description = "Signal to send instead of the daemon default.",
            };
            command.Options.Add(signal);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    await RunProjectOperationAsync(
                        "killing",
                        "killed",
                        token => app.KillAsync(
                            parseResult.GetValue(signal),
                            token),
                        console,
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command ListCommand(ComposeFlags flags)
        {
            Command command = new("ls", "List Compose projects.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    IList<ContainerListResponse> containers = await client.Containers
                        .ListContainersAsync(
                            new ContainersListParameters { All = true },
                            cancellationToken)
                        .ConfigureAwait(false);
                    IReadOnlyList<ComposeProjectSummary> projects =
                        ProjectSummaries(containers);
                    WriteComposeProjects(console, projects, containers);
                    return 0;
                });
            return command;
        }

        private static Command PauseCommand(ComposeFlags flags)
        {
            Command command = new("pause", "Pause all project containers.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    await RunProjectOperationAsync(
                        "pausing",
                        "paused",
                        token => app.PauseAsync(token),
                        console,
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command PortCommand(ComposeFlags flags)
        {
            Command command = new(
                "port",
                "Print public ports for a service container.");
            Option<string> protocol = new("--protocol")
            {
                Description = "Port protocol.",
                DefaultValueFactory = _ => "tcp",
            };
            protocol.AcceptOnlyFromAmong("tcp", "udp", "sctp");
            Argument<string> service = new("service")
            {
                Description = "Service whose container to inspect.",
            };
            Argument<int> privatePort = new("private_port")
            {
                Description = "Container port without its protocol suffix.",
            };
            command.Options.Add(protocol);
            command.Arguments.Add(service);
            command.Arguments.Add(privatePort);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    IReadOnlyList<ComposePortBinding> bindings = await app.PortAsync(
                        parseResult.GetRequiredValue(service),
                        parseResult.GetRequiredValue(privatePort),
                        parseResult.GetRequiredValue(protocol),
                        cancellationToken).ConfigureAwait(false);
                    foreach (ComposePortBinding binding in bindings)
                        console.WriteLine(PublishedAddress(binding));

                    return 0;
                });
            return command;
        }

        private static Command PublishCommand(ComposeFlags flags)
        {
            Command command = new(
                "publish",
                "Publish the resolved project as a verified OCI Compose artifact.");
            Option<bool> insecure = new("--insecure")
            {
                Description = "Use HTTP instead of HTTPS for the registry.",
            };
            Option<string?> username = new("--username", "-u")
            {
                Description = "Registry user name for this invocation.",
            };
            Option<string?> password = new("--password")
            {
                Description = "Registry password for this invocation.",
            };
            Argument<string> artifact = new("reference")
            {
                Description = "OCI reference as oci://registry/repository:tag.",
            };
            command.Options.Add(insecure);
            command.Options.Add(username);
            command.Options.Add(password);
            command.Arguments.Add(artifact);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    ComposeOciArtifactReference reference = ComposeOciArtifactReference.Parse(
                        parseResult.GetRequiredValue(artifact));
                    string? user = parseResult.GetValue(username);
                    string? secret = parseResult.GetValue(password);
                    if ((user is null) != (secret is null))
                    {
                        throw new DockerConfigurationException(
                            "OCI publish requires both --username and --password.");
                    }

                    using DockerClient docker = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        docker,
                        Bind(parseResult, flags));
                    ComposeOciArtifact payload = ComposeOciArtifactBuilder.Create(app.Project);
                    BasicRegistryCredentialProvider? credentials = user is null
                        ? null
                        : new BasicRegistryCredentialProvider(user, secret!);
                    using OciDistributionClient registry = new(
                        RegistryUri(reference, parseResult.GetValue(insecure)),
                        credentials);
                    await ComposeOciArtifactRegistry.PublishAsync(
                        registry,
                        reference.Repository,
                        reference.Reference,
                        payload,
                        cancellationToken).ConfigureAwait(false);
                    console.WriteLine(payload.ManifestDigest);
                    return 0;
                });
            return command;
        }

        private static Command PushCommand(ComposeFlags flags)
        {
            Command command = new("push", "Push service images.");
            Option<bool> ignoreFailures = new(
                "--ignore-push-failures")
            {
                Description = "Return success after reporting any failed image.",
            };
            Option<bool> quiet = new("--quiet", "-q")
            {
                Description = "Suppress non-error progress output.",
            };
            Option<string?> username = new("--username", "-u")
            {
                Description = "Registry user name for this invocation.",
            };
            Option<string?> password = new("--password")
            {
                Description = "Registry password for this invocation.",
            };
            command.Options.Add(ignoreFailures);
            command.Options.Add(quiet);
            command.Options.Add(username);
            command.Options.Add(password);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    bool quietOutput = parseResult.GetValue(quiet);
                    bool succeeded = true;
                    ConsoleProgressBar bar = new(console);
                    await foreach (DockerProgressUpdate update in app.PushProgressAsync(
                        new ImagePushParameters
                        {
                            Authentication = RegistryCredentials(
                                parseResult.GetValue(username),
                                parseResult.GetValue(password)),
                        },
                        cancellationToken).ConfigureAwait(false))
                    {
                        if (update.State == DockerProgressState.Failed)
                        {
                            succeeded = false;
                            bar.Stop();
                            console.Error(PushFailureText(update));
                            continue;
                        }

                        if (!quietOutput)
                        {
                            bar.Report(
                                ProgressLabel(update),
                                ProgressText.Fraction(update.Detail, update.Message),
                                update.Message);
                        }
                    }

                    if (!quietOutput)
                        bar.Complete("push");
                    else if (succeeded)
                        console.WriteLine("push complete");

                    return succeeded || parseResult.GetValue(ignoreFailures) ? 0 : 1;
                });
            return command;
        }

        private static Command RestartCommand(ComposeFlags flags)
        {
            Command command = new("restart", "Restart project containers.");
            Argument<string[]> services = ServicesArgument("Services to restart.");
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    if (selection is null)
                    {
                        await RunProjectOperationAsync(
                            "restarting",
                            "restarted",
                            token => app.RestartAsync(token),
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await RunProjectOperationAsync(
                            "restarting",
                            "restarted",
                            token => app.Executor.RestartAsync(
                                app.Project,
                                selection,
                                token),
                            console,
                            cancellationToken).ConfigureAwait(false);
                    }

                    return 0;
                });
            return command;
        }

        private static Command RemoveCommand(ComposeFlags flags)
        {
            Command command = new("rm", "Remove stopped project containers.");
            Option<bool> force = new("--force", "-f")
            {
                Description = "Remove running containers as well.",
            };
            Option<bool> volumes = new("--volumes", "-v")
            {
                Description = "Remove anonymous volumes associated with containers.",
            };
            command.Options.Add(force);
            command.Options.Add(volumes);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    await RunProjectOperationAsync(
                        "removing",
                        "removed",
                        token => app.RmAsync(
                            new ComposeRmOptions
                            {
                                Force = parseResult.GetValue(force),
                                RemoveAnonymousVolumes = parseResult.GetValue(volumes),
                            },
                            token),
                        console,
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command ScaleCommand(ComposeFlags flags)
        {
            Command command = new("scale", "Set service replica counts.");
            Argument<string[]> scales = new("scales")
            {
                Description = "Replicas as SERVICE=COUNT. Repeat as needed.",
                Arity = ArgumentArity.OneOrMore,
            };
            command.Arguments.Add(scales);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    IReadOnlyList<ComposeScaleResult> results = await app.ScaleAsync(
                        ScaleTargets(parseResult.GetRequiredValue(scales)),
                        cancellationToken).ConfigureAwait(false);
                    foreach (ComposeScaleResult result in results)
                    {
                        console.WriteLine(string.Join(
                            '\t',
                            result.Service,
                            Number(result.DesiredReplicas),
                            string.Join(',', result.Created),
                            string.Join(',', result.Removed)));
                    }

                    return 0;
                });
            return command;
        }

        private static Command StartCommand(ComposeFlags flags)
        {
            Command command = new("start", "Start project containers.");
            Argument<string[]> services = ServicesArgument("Services to start.");
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    Func<CancellationToken, Task> operation;
                    if (selection is null)
                        operation = token => app.StartAsync(cancellationToken: token);
                    else
                        operation = token => app.StartAsync(selection, token);

                    await RunProjectOperationAsync(
                        "starting",
                        "started",
                        operation,
                        console,
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command StatsCommand(ComposeFlags flags)
        {
            Command command = new("stats", "Stream service resource statistics.");
            Option<bool> noStream = new("--no-stream")
            {
                Description = "Return one statistics sample per container.",
            };
            Argument<string[]> services = ServicesArgument("Services to inspect.");
            command.Options.Add(noStream);
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    bool once = parseResult.GetValue(noStream);
                    ContainerStatsParameters parameters = new()
                    {
                        Stream = !once,
                        OneShot = once ? true : null,
                    };
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    IAsyncEnumerable<ComposeStatsFrame> frames = selection is null
                        ? app.GetStatsAsync(
                            parameters: parameters,
                            cancellationToken: cancellationToken)
                        : app.GetStatsAsync(selection, parameters, cancellationToken);
                    bool header = false;
                    await foreach (ComposeStatsFrame frame in frames.ConfigureAwait(false))
                    {
                        if (!header)
                        {
                            DockerStats.WriteHeader(console);
                            header = true;
                        }

                        DockerStats.WriteSample(console, frame.Stats);
                    }

                    return 0;
                });
            return command;
        }

        private static Command StopCommand(ComposeFlags flags)
        {
            Command command = new("stop", "Stop project containers.");
            Argument<string[]> services = ServicesArgument("Services to stop.");
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    Func<CancellationToken, Task> operation;
                    if (selection is null)
                        operation = token => app.StopAsync(cancellationToken: token);
                    else
                        operation = token => app.StopAsync(selection, token);

                    await RunProjectOperationAsync(
                        "stopping",
                        "stopped",
                        operation,
                        console,
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command TopCommand(ComposeFlags flags)
        {
            Command command = new("top", "List processes in project containers.");
            Option<string?> psArguments = new("--ps-args")
            {
                Description = "Arguments passed to the container's ps command.",
            };
            command.Options.Add(psArguments);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ContainerProcessesParameters parameters =
                        new()
                        {
                            PsArguments = parseResult.GetValue(psArguments),
                        };
                    IReadOnlyList<ComposeTopResult> results = await app.TopAsync(
                        parameters,
                        cancellationToken).ConfigureAwait(false);
                    foreach (ComposeTopResult result in results)
                        WriteTopResult(console, result);

                    return 0;
                });
            return command;
        }

        private static Command UnpauseCommand(ComposeFlags flags)
        {
            Command command = new("unpause", "Unpause all project containers.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    await RunProjectOperationAsync(
                        "unpausing",
                        "unpaused",
                        token => app.UnpauseAsync(token),
                        console,
                        cancellationToken).ConfigureAwait(false);
                    return 0;
                });
            return command;
        }

        private static Command VersionCommand(ComposeFlags flags)
        {
            Command command = new(
                "version",
                "Print ndocker, Compose library, and daemon versions.");
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    console.WriteLine($"ndocker {AssemblyVersion(typeof(ComposeCommand))}");
                    console.WriteLine(
                        $"Compose {AssemblyVersion(typeof(ComposeLocalApp))}");
                    using DockerClient client = OpenClient(parseResult, flags);
                    DockerVersionResponse version = await client.System
                        .GetVersionAsync(cancellationToken)
                        .ConfigureAwait(false);
                    console.WriteLine($"Version: {version.Version}");
                    console.WriteLine($"ApiVersion: {version.ApiVersion}");
                    console.WriteLine($"Os: {version.OperatingSystem}");
                    console.WriteLine($"Arch: {version.Architecture}");
                    return 0;
                });
            return command;
        }

        private static Command VolumesCommand(ComposeFlags flags)
        {
            Command command = new("volumes", "List volumes used by services.");
            Argument<string[]> services = ServicesArgument("Services whose volumes to list.");
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    IReadOnlyList<VolumeResponse> volumes = selection is null
                        ? await app.VolumesAsync(cancellationToken: cancellationToken)
                            .ConfigureAwait(false)
                        : await app.VolumesAsync(selection, cancellationToken).ConfigureAwait(false);
                    List<string[]> rows = [];
                    foreach (VolumeResponse volume in volumes)
                        rows.Add([volume.Name, volume.Driver]);

                    DockerCliText.WriteTable(
                        console,
                        ["VOLUME NAME", "DRIVER"],
                        rows);

                    return 0;
                });
            return command;
        }

        private static Command WaitCommand(ComposeFlags flags)
        {
            Command command = new("wait", "Wait for project containers to stop.");
            Argument<string[]> services = ServicesArgument("Services to wait for.");
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    ComposeServiceSelection? selection = ServiceSelection(
                        parseResult.GetValue(services));
                    IReadOnlyList<ComposeWaitResult> results = selection is null
                        ? await app.WaitAsync(cancellationToken: cancellationToken)
                            .ConfigureAwait(false)
                        : await app.WaitAsync(selection, cancellationToken).ConfigureAwait(false);
                    foreach (ComposeWaitResult result in results)
                    {
                        console.WriteLine(string.Join(
                            '\t',
                            result.Service,
                            result.Container,
                            Number(result.ExitCode)));
                    }

                    return 0;
                });
            return command;
        }

        private static Command WatchCommand(ComposeFlags flags)
        {
            Command command = new(
                "watch",
                "Watch declared sources and apply sync or restart actions.");
            Option<string[]> sourceRoot = new("--source-root")
            {
                Description = "Approved host root for declared watch sources. Repeat as needed.",
                Arity = ArgumentArity.ZeroOrMore,
            };
            Option<bool> allowSecrets = new("--allow-secrets")
            {
                Description = "Allow explicitly named secret-bearing watch sources.",
            };
            Option<int> debounce = new("--debounce")
            {
                Description = "Milliseconds used to coalesce file changes.",
                DefaultValueFactory = _ => 200,
            };
            Argument<string[]> services = ServicesArgument("Services to watch.");
            command.Options.Add(sourceRoot);
            command.Options.Add(allowSecrets);
            command.Options.Add(debounce);
            command.Arguments.Add(services);
            Handle(
                command,
                async (parseResult, console, cancellationToken) =>
                {
                    IReadOnlyList<string> roots = Values(parseResult, sourceRoot);
                    if (roots.Count == 0)
                    {
                        throw new DockerConfigurationException(
                            "Compose watch requires at least one --source-root.");
                    }

                    using DockerClient client = OpenClient(parseResult, flags);
                    ComposeLocalApp app = ComposeSessions.Open(
                        client,
                        Bind(parseResult, flags));
                    IReadOnlyList<string> selected = parseResult.GetValue(services) ?? [];
                    if (selected.Count == 0)
                    {
                        selected = app.Project.Services.Keys
                            .OrderBy(service => service, StringComparer.Ordinal)
                            .ToArray();
                    }

                    ComposeWatchPolicy policy = new()
                    {
                        ApprovedRoots = roots,
                        AllowSecretBearingFiles = parseResult.GetValue(allowSecrets),
                    };
                    List<ComposeWatchPlanItem> plan = [];
                    foreach (string service in selected)
                    {
                        plan.AddRange(ComposeWatchPlanner.CreatePlan(
                            app.Project,
                            service,
                            policy));
                    }

                    if (plan.Count == 0)
                    {
                        throw new DockerConfigurationException(
                            "The selected services have no develop.watch rules.");
                    }

                    if (plan.Any(item => item.Action == ComposeWatchAction.Rebuild))
                    {
                        throw new DockerConfigurationException(
                            "Compose watch rebuild actions require a supported Compose build command.");
                    }

                    int quietMilliseconds = parseResult.GetValue(debounce);
                    if (quietMilliseconds < 0)
                        throw new DockerConfigurationException("--debounce cannot be negative.");

                    TimeSpan quietPeriod = TimeSpan.FromMilliseconds(quietMilliseconds);
                    await using ComposeWatchSession session = ComposeWatchSession.Start(plan);
                    await foreach (IReadOnlyList<ComposeWatchChange> batch in
                        ComposeWatchDebouncer.CoalesceAsync(
                            session.GetChangesAsync(cancellationToken),
                            quietPeriod,
                            cancellationToken).ConfigureAwait(false))
                    {
                        foreach (ComposeWatchChange change in batch)
                        {
                            console.WriteLine(string.Join(
                                '\t',
                                change.ChangeType,
                                change.Item.Service,
                                change.FullPath));
                            await ComposeWatchDispatcher.DispatchAsync(
                                app.Executor,
                                app.Project,
                                change,
                                cancellationToken: cancellationToken).ConfigureAwait(false);
                        }
                    }

                    return 0;
                });
            return command;
        }

        private static void Handle(
            Command command,
            Func<ParseResult, CliConsole, CancellationToken, Task<int>> action)
        {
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
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (IsReported(exception))
                    {
                        WriteReported(console, exception);
                        return 1;
                    }
                });
        }

        private static async Task RunProjectOperationAsync(
            string runningText,
            string completedText,
            Func<CancellationToken, Task> operation,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            using ConsoleSpinner spinner = new(console, runningText);
            await spinner.RunAsync(
                operation,
                completedText,
                cancellationToken).ConfigureAwait(false);
        }

        private static Argument<string[]> ServicesArgument(string description)
        {
            return new Argument<string[]>("services")
            {
                Description = description,
                Arity = ArgumentArity.ZeroOrMore,
            };
        }

        private static ComposeServiceSelection? ServiceSelection(
            IReadOnlyCollection<string>? services)
        {
            if (services is null || services.Count == 0)
                return null;

            return new ComposeServiceSelection(services);
        }

        private static (string? repository, string? tag) SplitImageTarget(string? target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return (null, null);

            int slash = target.LastIndexOf('/');
            int colon = target.LastIndexOf(':');
            if (colon <= slash)
                return (target, null);

            if (colon == target.Length - 1)
                throw new DockerConfigurationException("An image tag cannot be empty.");

            if (colon == 0)
                throw new DockerConfigurationException("An image repository cannot be empty.");

            return (target[..colon], target[(colon + 1)..]);
        }

        private static async Task CopyAsync(
            ComposeLocalApp app,
            string source,
            string destination,
            ContainerArchiveExtractParameters options,
            CancellationToken cancellationToken)
        {
            bool fromContainer = TrySplitContainerPath(
                source,
                out string? fromService,
                out string? fromPath);
            bool toContainer = TrySplitContainerPath(
                destination,
                out string? toService,
                out string? toPath);
            if (fromContainer == toContainer)
            {
                throw new DockerConfigurationException(
                    "Compose cp requires exactly one container path.");
            }

            if (fromContainer)
            {
                await using ContainerArchiveResponse downloaded = await app.CopyFromAsync(
                    fromService!,
                    fromPath!,
                    cancellationToken).ConfigureAwait(false);
                await WriteBinaryAsync(
                    downloaded.Stream,
                    destination,
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            if (source == "-")
            {
                await app.CopyToAsync(
                    toService!,
                    toPath!,
                    System.Console.OpenStandardInput(),
                    options,
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            if (!File.Exists(source) && !Directory.Exists(source))
                throw new FileNotFoundException("Local copy source not found.", source);

            using MemoryStream archive = new();
            if (Directory.Exists(source))
            {
                WriteLocalArchive(archive, source, Stream.Null);
            }
            else
            {
                using FileStream input = File.OpenRead(source);
                WriteLocalArchive(archive, source, input);
            }

            archive.Position = 0;
            await app.CopyToAsync(
                toService!,
                toPath!,
                archive,
                options,
                cancellationToken).ConfigureAwait(false);
        }

        private static bool TrySplitContainerPath(
            string value,
            out string? service,
            out string? path)
        {
            bool windowsDrive = value.Length > 2
                && value[1] == ':'
                && (value[2] == '/' || value[2] == '\\')
                && char.IsAsciiLetter(value[0]);
            if (windowsDrive)
            {
                service = null;
                path = null;
                return false;
            }

            int separator = value.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0 || separator == value.Length - 1)
            {
                service = null;
                path = null;
                return false;
            }

            service = value[..separator];
            if (service.Contains('/', StringComparison.Ordinal)
                || service.Contains('\\', StringComparison.Ordinal))
            {
                throw new DockerConfigurationException(
                    $"Invalid Compose service in copy path '{value}'.");
            }

            path = value[(separator + 1)..];
            return true;
        }

        private static void WriteLocalArchive(
            Stream output,
            string source,
            Stream input)
        {
            using TarWriter writer = new(
                output,
                TarEntryFormat.Pax,
                leaveOpen: true);
            string root = ArchiveRoot(source);
            if (Directory.Exists(source))
            {
                WriteDirectoryEntry(writer, root, new DirectoryInfo(source));
                WriteDirectoryContents(writer, source, root);
                return;
            }

            WriteFileEntry(
                writer,
                root,
                new FileInfo(source),
                input);
        }

        private static string ArchiveRoot(string source)
        {
            string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
            string name = Path.GetFileName(fullPath);
            return string.IsNullOrEmpty(name) ? "root" : name;
        }

        private static void WriteDirectoryContents(
            TarWriter writer,
            string directory,
            string archivePath)
        {
            foreach (string child in Directory.EnumerateDirectories(directory)
                .Order(StringComparer.Ordinal))
            {
                DirectoryInfo info = new(child);
                string name = TarPath(Path.Combine(archivePath, info.Name));
                if (info.LinkTarget is null)
                {
                    WriteDirectoryEntry(writer, name, info);
                    WriteDirectoryContents(writer, child, name);
                }
                else
                {
                    WriteSymbolicLink(writer, name, info.LinkTarget);
                }
            }

            foreach (string child in Directory.EnumerateFiles(directory)
                .Order(StringComparer.Ordinal))
            {
                FileInfo info = new(child);
                string name = TarPath(Path.Combine(archivePath, info.Name));
                if (info.LinkTarget is not null)
                {
                    WriteSymbolicLink(writer, name, info.LinkTarget);
                    continue;
                }

                using FileStream input = File.OpenRead(child);
                WriteFileEntry(writer, name, info, input);
            }
        }

        private static void WriteDirectoryEntry(
            TarWriter writer,
            string name,
            DirectoryInfo directory)
        {
            PaxTarEntry entry = new(
                TarEntryType.Directory,
                name.TrimEnd('/') + "/")
            {
                Mode = (UnixFileMode)Convert.ToInt32("755", 8),
                ModificationTime = new DateTimeOffset(directory.LastWriteTimeUtc),
            };
            writer.WriteEntry(entry);
        }

        private static void WriteFileEntry(
            TarWriter writer,
            string name,
            FileInfo file,
            Stream input)
        {
            PaxTarEntry entry = new(TarEntryType.RegularFile, name)
            {
                DataStream = input,
                Mode = (UnixFileMode)Convert.ToInt32("644", 8),
                ModificationTime = new DateTimeOffset(file.LastWriteTimeUtc),
            };
            writer.WriteEntry(entry);
        }

        private static void WriteSymbolicLink(
            TarWriter writer,
            string name,
            string target)
        {
            PaxTarEntry entry = new(
                TarEntryType.SymbolicLink,
                name)
            {
                LinkName = target.Replace('\\', '/'),
                Mode = (UnixFileMode)Convert.ToInt32("777", 8),
                ModificationTime = DateTimeOffset.UnixEpoch,
            };
            writer.WriteEntry(entry);
        }

        private static string TarPath(string path)
        {
            return path.Replace(Path.DirectorySeparatorChar, '/');
        }

        private static async Task WriteBinaryAsync(
            Stream source,
            string? destination,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(destination) || destination == "-")
            {
                Stream consoleOutput = System.Console.OpenStandardOutput();
                await source.CopyToAsync(consoleOutput, cancellationToken).ConfigureAwait(false);
                await consoleOutput.FlushAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            await using FileStream fileOutput = File.Create(destination);
            await source.CopyToAsync(fileOutput, cancellationToken).ConfigureAwait(false);
            await fileOutput.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<string>> EventFilters(
            IReadOnlyList<string> filters)
        {
            if (filters.Count == 0)
                return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

            Dictionary<string, List<string>> values =
                new(StringComparer.Ordinal);
            foreach (string filter in filters)
            {
                int separator = filter.IndexOf('=', StringComparison.Ordinal);
                if (separator <= 0 || separator == filter.Length - 1)
                {
                    throw new DockerConfigurationException(
                        $"Event filter '{filter}' must use KEY=VALUE.");
                }

                string name = filter[..separator];
                if (!values.TryGetValue(name, out List<string>? entries))
                {
                    entries = [];
                    values.Add(name, entries);
                }

                entries.Add(filter[(separator + 1)..]);
            }

            return values.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<string>)pair.Value,
                StringComparer.Ordinal);
        }

        private static void WriteEvent(CliConsole console, ComposeEvent frame)
        {
            console.WriteLine(DockerCliText.FormatEvent(frame.Event));
        }

        private static IReadOnlyList<ComposeProjectSummary> ProjectSummaries(
            IEnumerable<ContainerListResponse> containers)
        {
            return containers
                .Where(container => container.Labels is not null
                    && container.Labels.ContainsKey("com.docker.compose.project"))
                .GroupBy(
                    container => container.Labels["com.docker.compose.project"],
                    StringComparer.Ordinal)
                .Select(group => new ComposeProjectSummary(
                    group.Key,
                    group.Select(container => container.Labels.TryGetValue(
                        "com.docker.compose.service",
                        out string? service)
                        ? service
                        : string.Empty)
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(service => service, StringComparer.Ordinal)
                        .ToArray(),
                    group.Count()))
                .OrderBy(project => project.Name, StringComparer.Ordinal)
                .ToArray();
        }

        private static void WriteComposePs(
            CliConsole console,
            IReadOnlyList<ContainerListResponse> containers)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<string[]> rows = new(containers.Count);
            foreach (ContainerListResponse container in containers)
            {
                rows.Add(
                [
                    ComposeContainerName(container.Names),
                    container.Image,
                    container.Command,
                    ServiceName(container),
                    DockerCliText.Ago(container.Created, now),
                    ComposeContainerStatus(container),
                    ComposePorts(container.Ports),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                [
                    "NAME",
                    "IMAGE",
                    "COMMAND",
                    "SERVICE",
                    "CREATED",
                    "STATUS",
                    "PORTS",
                ],
                rows);
        }

        private static void WriteComposeProjects(
            CliConsole console,
            IReadOnlyList<ComposeProjectSummary> projects,
            IEnumerable<ContainerListResponse> containers)
        {
            Dictionary<string, List<ContainerListResponse>> grouped =
                new(StringComparer.Ordinal);
            foreach (ContainerListResponse container in containers)
            {
                if (container.Labels is null
                    || !container.Labels.TryGetValue(
                        "com.docker.compose.project",
                        out string? project)
                    || project is null)
                    continue;

                if (!grouped.TryGetValue(
                    project,
                    out List<ContainerListResponse>? members))
                {
                    members = [];
                    grouped.Add(project, members);
                }

                members.Add(container);
            }

            List<string[]> rows = new(projects.Count);
            foreach (ComposeProjectSummary project in projects)
            {
                string status = string.Empty;
                if (grouped.TryGetValue(
                    project.Name,
                    out List<ContainerListResponse>? members))
                    status = ProjectStatus(members);

                rows.Add([project.Name, status, string.Empty]);
            }

            DockerCliText.WriteTable(
                console,
                ["NAME", "STATUS", "CONFIG FILES"],
                rows);
        }

        private static string ProjectStatus(
            IReadOnlyList<ContainerListResponse> containers)
        {
            Dictionary<string, int> counts = new(StringComparer.Ordinal);
            foreach (ContainerListResponse container in containers)
            {
                if (string.IsNullOrEmpty(container.State))
                    continue;

                counts.TryGetValue(container.State, out int count);
                counts[container.State] = count + 1;
            }

            if (counts.Count == 1
                && counts.TryGetValue("running", out int running))
            {
                return "running("
                    + running.ToString(CultureInfo.InvariantCulture)
                    + ")";
            }

            string[] order =
            [
                "restarting",
                "paused",
                "running",
                "created",
                "exited",
                "dead",
                "removing",
            ];
            List<string> parts = [];
            foreach (string state in order)
            {
                if (!counts.TryGetValue(state, out int count))
                    continue;

                counts.Remove(state);
                parts.Add(StateCount(state, count));
            }

            foreach (KeyValuePair<string, int> pair in counts
                .OrderBy(pair => pair.Key, StringComparer.Ordinal))
                parts.Add(StateCount(pair.Key, pair.Value));

            return string.Join(", ", parts);
        }

        private static string StateCount(string state, int count)
        {
            return state
                + "("
                + count.ToString(CultureInfo.InvariantCulture)
                + ")";
        }

        private static string ComposeContainerName(IReadOnlyList<string> names)
        {
            foreach (string name in names)
            {
                string trimmed = name.TrimStart('/');
                if (!trimmed.Contains('/', StringComparison.Ordinal))
                    return trimmed;
            }

            return string.Empty;
        }

        private static string ComposeContainerStatus(ContainerListResponse container)
        {
            if (!string.IsNullOrEmpty(container.Status))
                return container.Status;

            return container.State;
        }

        private static string ComposePorts(IReadOnlyList<ContainerListPort> ports)
        {
            if (ports.Count == 0)
                return string.Empty;

            List<string> cells = new(ports.Count);
            foreach (ContainerListPort port in ports)
            {
                string protocol = string.IsNullOrEmpty(port.Type)
                    ? "tcp"
                    : port.Type;
                string published = port.PublicPort.ToString(
                    CultureInfo.InvariantCulture);
                string privatePort = port.PrivatePort.ToString(
                    CultureInfo.InvariantCulture);
                string binding = published + "->" + privatePort + "/" + protocol;
                if (!string.IsNullOrEmpty(port.Ip))
                    binding = port.Ip + ":" + binding;

                cells.Add(binding);
            }

            return string.Join(", ", cells);
        }

        private static string PublishedAddress(ComposePortBinding binding)
        {
            string host = string.IsNullOrWhiteSpace(binding.HostIp)
                ? "0.0.0.0"
                : binding.HostIp;
            if (host.Contains(':', StringComparison.Ordinal))
                host = $"[{host}]";

            return host + ":" + binding.HostPort;
        }

        private static Uri RegistryUri(
            ComposeOciArtifactReference reference,
            bool insecure)
        {
            string scheme = insecure ? Uri.UriSchemeHttp : Uri.UriSchemeHttps;
            try
            {
                return new Uri($"{scheme}://{reference.Registry}/");
            }
            catch (UriFormatException exception)
            {
                throw new DockerConfigurationException(exception.Message);
            }
        }

        private static string RenderConfig(
            ComposeRequest request,
            string? format,
            bool stack)
        {
            ComposeAppBuilder builder = ComposeSessions.CreateBuilder(request);
            bool json = string.Equals(format, "json", StringComparison.Ordinal);
            if (stack && json)
                return builder.BuildStackJson();

            if (stack)
                return builder.BuildStackYaml();

            if (json)
                return builder.BuildJson();

            return builder.BuildYaml();
        }

        private static ComposeRequest Bind(ParseResult parseResult, ComposeFlags flags)
        {
            return new ComposeRequest
            {
                Files = Values(parseResult, flags.Files),
                ProjectName = parseResult.GetValue(flags.ProjectName),
                ProjectDirectory = parseResult.GetValue(flags.ProjectDirectory),
                EnvFiles = Values(parseResult, flags.EnvFiles),
                ValuesFiles = Values(parseResult, flags.ValuesFiles),
                Profiles = Values(parseResult, flags.Profiles),
                Sprig = parseResult.GetValue(flags.Sprig),
                Environment = ReadEnvironment(parseResult, flags.Environment),
            };
        }

        private static DockerClient OpenClient(ParseResult parseResult, ComposeFlags flags)
        {
            try
            {
                return DockerClients.Create(
                    parseResult.GetValue(flags.Host),
                    parseResult.GetValue(flags.Context));
            }
            catch (ArgumentException exception)
            {
                throw new DockerConfigurationException(exception.Message);
            }
        }

#pragma warning disable SA1202
        /// <summary>
        /// Writes Compose log frames to <paramref name="console"/> as they arrive.
        /// </summary>
        /// <param name="frames">The daemon's multiplexed log stream.</param>
        /// <param name="console">The console to write to.</param>
        /// <param name="cancellationToken">A token that cancels the copy.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        /// <remarks>
        /// A frame that arrives with no newline is held until the next one, so a
        /// multi-line payload is not written as one line per frame. A carriage
        /// return inside a frame is a progress redraw, not a line ending.
        /// </remarks>
        internal static async Task WriteLogsAsync(
            IAsyncEnumerable<ComposeLogFrame> frames,
            CliConsole console,
            CancellationToken cancellationToken)
        {
            Dictionary<string, PendingLogLine> pending = new(StringComparer.Ordinal);
            char[]? characterBuffer = null;
            try
            {
                await foreach (ComposeLogFrame frame in frames
                    .WithCancellation(cancellationToken)
                    .ConfigureAwait(false))
                {
                    string name = string.IsNullOrEmpty(frame.Container)
                        ? frame.Service ?? string.Empty
                        : frame.Container;
                    if (!pending.TryGetValue(name, out PendingLogLine? line))
                    {
                        line = new PendingLogLine();
                        pending.Add(name, line);
                    }

                    int characterCount = line.Decoder.GetCharCount(frame.Frame.Payload.Span, flush: false);
                    if (characterBuffer is null || characterBuffer.Length < characterCount)
                    {
                        if (characterBuffer is not null)
                            ArrayPool<char>.Shared.Return(characterBuffer);
                        characterBuffer = ArrayPool<char>.Shared.Rent(characterCount);
                    }

                    int decoded = line.Decoder.GetChars(
                        frame.Frame.Payload.Span,
                        characterBuffer,
                        flush: false);
                    AppendLogText(console, name, line, characterBuffer.AsSpan(0, decoded));
                }

                foreach ((string name, PendingLogLine line) in pending)
                {
                    int finalCharacterCount = line.Decoder.GetCharCount([], flush: true);
                    if (characterBuffer is null || characterBuffer.Length < finalCharacterCount)
                    {
                        if (characterBuffer is not null)
                            ArrayPool<char>.Shared.Return(characterBuffer);
                        characterBuffer = ArrayPool<char>.Shared.Rent(finalCharacterCount);
                    }

                    int finalDecoded = line.Decoder.GetChars([], characterBuffer, flush: true);
                    AppendLogText(
                        console,
                        name,
                        line,
                        characterBuffer.AsSpan(0, finalDecoded));
                    if (line.Text.Length > 0)
                        WriteLogLine(console, name, line.Text.ToString());
                }
            }
            finally
            {
                if (characterBuffer is not null)
                    ArrayPool<char>.Shared.Return(characterBuffer);
            }
        }

        private static IReadOnlyList<string> Values(
            ParseResult parseResult,
            Option<string[]> option)
        {
            string[]? values = parseResult.GetValue(option);
            if (values is null || values.Length == 0)
                return [];

            return values;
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

#pragma warning restore SA1202

        private static void AppendLogText(
            CliConsole console,
            string name,
            PendingLogLine line,
            ReadOnlySpan<char> text)
        {
            foreach (char character in text)
            {
                if (character == '\n')
                {
                    if (line.SkipLineFeed)
                    {
                        line.SkipLineFeed = false;
                        continue;
                    }

                    FinishLogLine(console, name, line);
                    continue;
                }

                if (character == '\r')
                {
                    FinishLogLine(console, name, line);
                    line.SkipLineFeed = true;
                    continue;
                }

                line.SkipLineFeed = false;
                line.LineStarted = true;
                line.Text.Append(character);
                if (line.Text.Length >= MaxPendingLogLineLength)
                {
                    WriteLogLine(console, name, line.Text.ToString());
                    line.Text.Clear();
                }
            }
        }

        private static void FinishLogLine(CliConsole console, string name, PendingLogLine line)
        {
            if (line.Text.Length > 0 || !line.LineStarted)
                WriteLogLine(console, name, line.Text.ToString());
            line.Text.Clear();
            line.LineStarted = false;
        }

        private static void WriteLogLine(
            CliConsole console,
            string name,
            string line)
        {
            if (string.IsNullOrEmpty(name))
            {
                console.WriteLine(line);
                return;
            }

            console.WriteLine(name + "  | " + line);
        }

#pragma warning disable SA1202
        /// <summary>
        /// Returns the images the project's containers were started from.
        /// </summary>
        /// <param name="client">The Engine client.</param>
        /// <param name="containers">The project's containers.</param>
        /// <param name="cancellationToken">A token that cancels the lookups.</param>
        /// <returns>
        /// One entry per distinct image reference, in the order the first container
        /// used it. A reference the daemon no longer has is skipped rather than
        /// reported as an error, because the image being gone is not why the
        /// caller asked.
        /// </returns>
        internal static async Task<IList<ImagesListResponse>> ListProjectImagesAsync(
            DockerClient client,
            IReadOnlyList<ContainerListResponse> containers,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(containers);

            IReadOnlyList<string> references = ProjectImageReferences(containers);
            List<ImagesListResponse> images = [];
            if (references.Count > 0)
            {
                ImagesListParameters filtered = new()
                {
                    Filters = new Dictionary<string, IReadOnlyList<string>>
                    {
                        ["reference"] = references,
                    },
                };
                try
                {
                    IList<ImagesListResponse> matches = await client.Images
                        .ListImagesAsync(filtered, cancellationToken)
                        .ConfigureAwait(false);
                    images.AddRange(matches);
                }
                catch (DockerApiException exception) when (
                    exception.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    IList<ImagesListResponse> all = await client.Images
                        .ListImagesAsync(
                            new ImagesListParameters(),
                            cancellationToken)
                        .ConfigureAwait(false);
                    images.AddRange(all);
                }
            }

            HashSet<string> inspected = new(StringComparer.Ordinal);
            foreach (ContainerListResponse container in containers)
            {
                if (FindProjectImage(container, images) is not null
                    || string.IsNullOrWhiteSpace(container.ImageId)
                    || !inspected.Add(container.ImageId))
                {
                    continue;
                }

                try
                {
                    ImageInspectResponse image = await client.Images
                        .InspectImageAsync(container.ImageId, cancellationToken)
                        .ConfigureAwait(false);
                    images.Add(ComposeImageSummary(image, container.ImageId));
                }
                catch (DockerApiException exception) when (
                    exception.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // Keep the existing Docker-compatible row with empty metadata
                    // when a stale container references an image that is gone.
                }
            }

            return images;
        }

        /// <summary>
        /// Returns the image references a set of containers was started from.
        /// </summary>
        /// <param name="containers">The containers to read.</param>
        /// <returns>
        /// The references in first-seen order, with duplicates and container ids
        /// removed, so a caller can pass them to an image listing without
        /// repeating a row.
        /// </returns>
        internal static IReadOnlyList<string> ProjectImageReferences(
            IReadOnlyList<ContainerListResponse> containers)
        {
            ArgumentNullException.ThrowIfNull(containers);

            List<string> references = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (ContainerListResponse container in containers)
            {
                if (IsImageReference(container.Image) && seen.Add(container.Image))
                    references.Add(container.Image);
            }

            return references;
        }

        private static bool IsImageReference(string value)
        {
            if (string.IsNullOrWhiteSpace(value)
                || value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "<none>", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int digest = value.IndexOf('@');
            if (digest > 0)
                value = value[..digest];

            int tag = value.LastIndexOf(':');
            int slash = value.LastIndexOf('/');
            if (tag > slash)
                value = value[..tag];

            if (value.Length < 12)
                return true;

            foreach (char character in value)
            {
                if (!Uri.IsHexDigit(character))
                    return true;
            }

            return false;
        }

        private static ImagesListResponse? FindProjectImage(
            ContainerListResponse container,
            IEnumerable<ImagesListResponse> images)
        {
            foreach (ImagesListResponse image in images)
            {
                if (!string.IsNullOrEmpty(container.ImageId)
                    && string.Equals(
                        ShortImageId(container.ImageId),
                        ShortImageId(image.Id),
                        StringComparison.Ordinal))
                {
                    return image;
                }

                if (image.RepositoryTags.Contains(container.Image, StringComparer.Ordinal)
                    || image.RepositoryDigests.Contains(
                        container.Image,
                        StringComparer.Ordinal))
                {
                    return image;
                }
            }

            return null;
        }

        private static ImagesListResponse ComposeImageSummary(
            ImageInspectResponse image,
            string containerImageId)
        {
            return new ImagesListResponse
            {
                Id = string.IsNullOrWhiteSpace(image.Id)
                    ? containerImageId
                    : image.Id,
                RepositoryTags = image.RepositoryTags,
                Size = image.Size,
                Created = image.Created?.ToUnixTimeSeconds() ?? 0,
            };
        }

        /// <summary>
        /// Writes the <c>docker images</c> table for a Compose project.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="containers">The project's containers.</param>
        /// <param name="images">The images the containers were started from.</param>
        /// <remarks>
        /// The columns are the ones <c>docker images</c> prints. A container whose
        /// image is not in <paramref name="images"/> still gets a row, because a
        /// project with a missing image is the case a reader needs to see.
        /// </remarks>
        internal static void WriteComposeImages(
            CliConsole console,
            IReadOnlyList<ContainerListResponse> containers,
            IList<ImagesListResponse> images)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<string[]> rows = [];
            foreach (ContainerListResponse container in containers)
            {
                string id = ShortImageId(container.ImageId);
                ImagesListResponse? image = FindProjectImage(container, images);
                (string repository, string tag) = SplitImage(container.Image);
                rows.Add(
                [
                    ComposeContainerName(container.Names),
                    repository,
                    tag,
                    id,
                    image is null ? string.Empty : DockerCliText.HumanSize(image.Size),
                    image is null || image.Created <= 0
                        ? string.Empty
                        : DockerCliText.Ago(image.Created, now),
                ]);
            }

            DockerCliText.WriteTable(
                console,
                ["CONTAINER", "REPOSITORY", "TAG", "IMAGE ID", "SIZE", "CREATED"],
                rows);
        }
#pragma warning restore SA1202

        private static (string repository, string tag) SplitImage(string reference)
        {
            if (string.IsNullOrEmpty(reference))
                return ("<none>", "<none>");

            int slash = reference.LastIndexOf('/');
            int colon = reference.LastIndexOf(':');
            if (colon <= slash)
                return (reference, "latest");

            return (reference[..colon], reference[(colon + 1)..]);
        }

        private static string ShortImageId(string id)
        {
            const string prefix = "sha256:";
            if (id.StartsWith(prefix, StringComparison.Ordinal))
                id = id[prefix.Length..];

            return id.Length <= 12 ? id : id[..12];
        }

        private static string PushFailureText(DockerProgressUpdate update)
        {
            if (string.IsNullOrWhiteSpace(update.Error))
                return "Image push failed.";

            return update.Error;
        }

        private static RegistryAuthentication? RegistryCredentials(
            string? username,
            string? password)
        {
            if ((username is null) != (password is null))
            {
                throw new DockerConfigurationException(
                    "Image push requires both --username and --password.");
            }

            if (username is null)
                return null;

            return new RegistryAuthentication
            {
                Username = username,
                Password = password,
            };
        }

        private static IReadOnlyDictionary<string, int> ScaleTargets(
            IReadOnlyList<string> scales)
        {
            Dictionary<string, int> targets = new(StringComparer.Ordinal);
            foreach (string scale in scales)
            {
                int separator = scale.LastIndexOf('=', StringComparison.Ordinal);
                if (separator <= 0 || separator == scale.Length - 1)
                {
                    throw new DockerConfigurationException(
                        $"Scale '{scale}' must use SERVICE=COUNT.");
                }

                string service = scale[..separator].Trim();
                string value = scale[(separator + 1)..];
                if (!int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int count))
                {
                    throw new DockerConfigurationException(
                        $"Scale count '{value}' must be a non-negative integer.");
                }

                targets[service] = count;
            }

            return targets;
        }

        private static string Number(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static void WriteTopResult(
            CliConsole console,
            ComposeTopResult result)
        {
            string title = string.IsNullOrEmpty(result.Container)
                ? result.Service
                : result.Container;
            console.WriteLine(title);
            if (result.Processes.Titles.Count == 0)
            {
                foreach (IReadOnlyList<string> process in result.Processes.Processes)
                    console.WriteLine(string.Join('\t', process));

                return;
            }

            List<string[]> rows = [];
            foreach (IReadOnlyList<string> process in result.Processes.Processes)
                rows.Add(process.ToArray());

            DockerCliText.WriteTable(console, result.Processes.Titles, rows);
        }

        private static string AssemblyVersion(Type type)
        {
            Version? version = type.Assembly.GetName().Version;
            return version?.ToString() ?? "0.0.0";
        }

        private static void WriteRunResult(CliConsole console, ComposeRunResult result)
        {
            if (result.ExitCode is long exitCode)
            {
                console.WriteLine(
                    result.Container
                    + " "
                    + exitCode.ToString(CultureInfo.InvariantCulture));
                return;
            }

            console.WriteLine(result.Container);
        }

        private static void WriteText(CliConsole console, string text)
        {
            console.Out.Write(text);
            if (!text.EndsWith('\n'))
                console.Out.WriteLine();
        }

        private static void WriteReported(CliConsole console, Exception exception)
        {
            console.Error(CliFailures.Describe(exception));
        }

        private static bool IsReported(Exception exception)
            => exception is DockerConfigurationException
                or DockerApiException
                or OciDistributionException
                or TemplateException
                or FileNotFoundException;

        private sealed class PendingLogLine
        {
            public Decoder Decoder { get; } = Encoding.UTF8.GetDecoder();

            public StringBuilder Text { get; } = new(MaxPendingLogLineLength);

            public bool LineStarted
            {
                get; set;
            }

            public bool SkipLineFeed
            {
                get; set;
            }
        }

        private static string ServiceName(ContainerListResponse container)
            => ComposeSessions.ServiceName(container);

        private static string ProgressLabel(DockerProgressUpdate update)
        {
            if (!string.IsNullOrEmpty(update.Scope))
                return update.Scope;

            return update.Resource;
        }

        private static CliConsole ConsoleFor(ParseResult parseResult)
        {
            InvocationConfiguration configuration = parseResult.InvocationConfiguration;
            return CliConsole.Create(configuration.Output, configuration.Error);
        }

        private sealed class BasicRegistryCredentialProvider
            : IOciRegistryCredentialProvider
        {
            private readonly OciRegistryCredential credential;

            public BasicRegistryCredentialProvider(string username, string password)
            {
                this.credential = OciRegistryCredential.Basic(username, password);
            }

            public ValueTask<OciRegistryCredential?> GetCredentialAsync(
                Uri requestUri,
                CancellationToken cancellationToken = default)
            {
                return ValueTask.FromResult<OciRegistryCredential?>(this.credential);
            }
        }

        private sealed class ComposeFlags
        {
            private ComposeFlags(
                Option<string[]> files,
                Option<string?> projectName,
                Option<string?> projectDirectory,
                Option<string[]> envFiles,
                Option<string[]> valuesFiles,
                Option<string[]> profiles,
                Option<bool> sprig,
                Option<string[]> environment,
                Option<string?> host,
                Option<string?> context)
            {
                this.Files = files;
                this.ProjectName = projectName;
                this.ProjectDirectory = projectDirectory;
                this.EnvFiles = envFiles;
                this.ValuesFiles = valuesFiles;
                this.Profiles = profiles;
                this.Sprig = sprig;
                this.Environment = environment;
                this.Host = host;
                this.Context = context;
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

            public Option<bool> Sprig
            {
                get;
            }

            public Option<string[]> Environment
            {
                get;
            }

            public Option<string?> Host
            {
                get;
            }

            public Option<string?> Context
            {
                get;
            }

            public static ComposeFlags Create()
            {
                Option<string[]> files = new("--file", "-f")
                {
                    Description =
                        "Compose file. Repeat to merge files. "
                        + "The default is the first existing compose.gotmpl, "
                        + "compose.yaml, compose.yml, docker-compose.gotmpl, "
                        + "docker-compose.yaml, or docker-compose.yml.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string?> projectName = new(
                    "--project-name",
                    "-p")
                {
                    Description = "Compose project name.",
                };
                Option<string?> projectDirectory = new(
                    "--project-directory")
                {
                    Description =
                        "Base directory for relative compose and env files.",
                };
                Option<string[]> envFiles = new("--env-file")
                {
                    Description =
                        "Dotenv file for Compose interpolation. "
                        + "Repeat to add files.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string[]> valuesFiles = new("--values")
                {
                    Description =
                        "JSON or YAML values for .gotmpl Compose files. "
                        + "Exposed as .values. Ignored when no file is .gotmpl. "
                        + "Repeat to merge files.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string[]> profiles = new("--profile")
                {
                    Description = "Compose profile to enable. Repeat to add profiles.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<bool> sprig = new("--sprig")
                {
                    Description =
                        "Render Go templates with the safe Sprig registry "
                        + "before Compose interpolation.",
                };
                Option<string[]> environment = new(
                    "--environment",
                    "-e")
                {
                    Description =
                        "Extra variable as NAME=VALUE. Repeat to add variables. "
                        + "Sprig .Env contains these pairs only.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                Option<string?> host = new("--host", "-H")
                {
                    Description = "Daemon socket to connect to.",
                };
                Option<string?> context = new("--context")
                {
                    Description = "Docker context name.",
                };
                return new ComposeFlags(
                    files,
                    projectName,
                    projectDirectory,
                    envFiles,
                    valuesFiles,
                    profiles,
                    sprig,
                    environment,
                    host,
                    context);
            }

            public void AddTo(Command command)
            {
                command.Options.Add(this.Files);
                command.Options.Add(this.ProjectName);
                command.Options.Add(this.ProjectDirectory);
                command.Options.Add(this.EnvFiles);
                command.Options.Add(this.ValuesFiles);
                command.Options.Add(this.Profiles);
                command.Options.Add(this.Sprig);
                command.Options.Add(this.Environment);
                command.Options.Add(this.Host);
                command.Options.Add(this.Context);
            }
        }
    }
}
