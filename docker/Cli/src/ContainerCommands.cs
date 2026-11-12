using System.CommandLine;
using System.CommandLine.Help;
using System.Formats.Tar;
using System.Globalization;
using System.Text;
using System.Text.Json;

using Neotales.Docker.Cli.Console;
using Neotales.Docker.Cli.Exec;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Container commands for the ndocker Engine API client.
    /// </summary>
    public static class ContainerCommands
    {
        /// <summary>
        /// Adds container commands to <paramref name="root"/>.
        /// </summary>
        /// <param name="root">The ndocker root command.</param>
        public static void AddTo(RootCommand root)
        {
            ArgumentNullException.ThrowIfNull(root);
            root.Subcommands.Add(RunCommand());
            root.Subcommands.Add(CreateCommand());
            root.Subcommands.Add(StartCommand());
            root.Subcommands.Add(StopCommand());
            root.Subcommands.Add(RestartCommand());
            root.Subcommands.Add(RemoveCommand());
            root.Subcommands.Add(RenameCommand());
            root.Subcommands.Add(KillCommand());
            root.Subcommands.Add(PauseCommand());
            root.Subcommands.Add(UnpauseCommand());
            root.Subcommands.Add(WaitCommand());
            root.Subcommands.Add(UpdateCommand());
            root.Subcommands.Add(LogsCommand());
            root.Subcommands.Add(StatsCommand());
            root.Subcommands.Add(TopCommand());
            root.Subcommands.Add(PortCommand());
            root.Subcommands.Add(DiffCommand());
            root.Subcommands.Add(AttachCommand());
            root.Subcommands.Add(ExportCommand());
            root.Subcommands.Add(CommitCommand());
            root.Subcommands.Add(CopyCommand());
            root.Subcommands.Add(CheckpointCommand());
        }

        private static Command RunCommand()
        {
            const string description = "Create and start a new container.";
            Command command = new("run", description);
            CreateInputs inputs = new();
            inputs.AddTo(command);
            AddDockerHelpOption(command);
            Option<bool> detach = CreateOption<bool>(
                "--detach",
                "Run the container in the background.",
                "-d");
            Option<string?> detachKeys = CreateOption<string?>(
                "--detach-keys",
                "Override the detach key sequence.");
            command.Options.Add(detach);
            command.Options.Add(detachKeys);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    RunContainerAsync(
                        host,
                        context,
                        inputs.Read(parseResult, parseResult.GetValue(detach)),
                        parseResult.GetValue(detach),
                        parseResult.GetValue(detachKeys),
                        cancellationToken));
            return command;
        }

        private static Command CreateCommand()
        {
            const string description = "Create a new container from an image.";
            Command command = new("create", description);
            CreateInputs inputs = new();
            inputs.AddTo(command);
            AddDockerHelpOption(command);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    CreateContainerAsync(
                        host,
                        context,
                        inputs.Read(parseResult),
                        cancellationToken));
            return command;
        }

        private static Command StartCommand()
        {
            const string description = "Start one or more stopped containers.";
            Command command = new("start", description);
            Option<string?> detachKeys = CreateOption<string?>(
                "--detach-keys",
                "Override the detach key sequence.");
            Option<string?> checkpoint = CreateOption<string?>(
                "--checkpoint",
                "Restore the container from this checkpoint.");
            Option<string?> checkpointDirectory = CreateOption<string?>(
                "--checkpoint-dir",
                "Directory that stores the checkpoint.");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(detachKeys);
            command.Options.Add(checkpoint);
            command.Options.Add(checkpointDirectory);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    StartContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(detachKeys),
                        parseResult.GetValue(checkpoint),
                        parseResult.GetValue(checkpointDirectory),
                        cancellationToken));
            return command;
        }

        private static Command StopCommand()
        {
            const string description = "Stop one or more running containers.";
            Command command = new("stop", description);
            Option<uint?> time = CreateOption<uint?>(
                "--time",
                "Seconds to wait before killing the container.",
                "-t");
            Option<string?> signal = CreateOption<string?>(
                "--signal",
                "Signal to send to the container.",
                "-s");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(time);
            command.Options.Add(signal);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    StopContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(time),
                        parseResult.GetValue(signal),
                        cancellationToken));
            return command;
        }

        private static Command RestartCommand()
        {
            const string description = "Restart one or more containers.";
            Command command = new("restart", description);
            Option<uint?> time = CreateOption<uint?>(
                "--time",
                "Seconds to wait before killing the container.",
                "-t");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(time);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    RestartContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(time),
                        cancellationToken));
            return command;
        }

        private static Command RemoveCommand()
        {
            const string description = "Remove one or more containers.";
            Command command = new("rm", description);
            Option<bool> force = CreateOption<bool>(
                "--force",
                "Force removal of a running container.",
                "-f");
            Option<bool> volumes = CreateOption<bool>(
                "--volumes",
                "Remove anonymous volumes associated with the container.",
                "-v");
            Option<bool> links = CreateOption<bool>(
                "--link",
                "Remove the specified link.");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(force);
            command.Options.Add(volumes);
            command.Options.Add(links);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    RemoveContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(force),
                        parseResult.GetValue(volumes),
                        parseResult.GetValue(links),
                        cancellationToken));
            return command;
        }

        private static Command RenameCommand()
        {
            const string description = "Rename a container.";
            Command command = new("rename", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Argument<string> name = RequiredArgument("name", "New container name.");
            command.Arguments.Add(container);
            command.Arguments.Add(name);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    RenameContainerAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetRequiredValue(name),
                        cancellationToken));
            return command;
        }

        private static Command KillCommand()
        {
            const string description = "Send a signal to one or more containers.";
            Command command = new("kill", description);
            Option<string?> signal = CreateOption<string?>(
                "--signal",
                "Signal to send to the container.",
                "-s");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(signal);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    KillContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(signal),
                        cancellationToken));
            return command;
        }

        private static Command PauseCommand()
        {
            const string description = "Pause one or more running containers.";
            Command command = new("pause", description);
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    PauseContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        true,
                        cancellationToken));
            return command;
        }

        private static Command UnpauseCommand()
        {
            const string description = "Unpause one or more paused containers.";
            Command command = new("unpause", description);
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    PauseContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        false,
                        cancellationToken));
            return command;
        }

        private static Command WaitCommand()
        {
            const string description = "Wait for one or more containers to stop.";
            Command command = new("wait", description);
            Option<string?> condition = CreateOption<string?>(
                "--condition",
                "Wait for the next stopped or not-running state.",
                "-c");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(condition);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    WaitContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(condition),
                        cancellationToken));
            return command;
        }

        private static Command UpdateCommand()
        {
            const string description = "Update container resource configuration.";
            Command command = new("update", description);
            Option<long?> cpuShares = CreateOption<long?>(
                "--cpu-shares",
                "Relative CPU weight.",
                "-c");
            Option<string?> memory = CreateOption<string?>(
                "--memory",
                "Memory limit in bytes, with an optional binary unit suffix.",
                "-m");
            Argument<string[]> containers = RequiredArguments(
                "containers",
                "Container names or IDs.");
            command.Options.Add(cpuShares);
            command.Options.Add(memory);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    UpdateContainersAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(containers),
                        parseResult.GetValue(cpuShares),
                        parseResult.GetValue(memory),
                        cancellationToken));
            return command;
        }

        private static Command LogsCommand()
        {
            const string description = "Fetch logs from a container.";
            Command command = new("logs", description);
            Option<bool> follow = CreateOption<bool>(
                "--follow",
                "Follow log output.",
                "-f");
            Option<string?> since = CreateOption<string?>(
                "--since",
                "Show logs after a timestamp or relative duration.");
            Option<string?> tail = CreateOption<string?>(
                "--tail",
                "Number of lines to show from the end, or all.",
                "-n");
            Option<bool> timestamps = CreateOption<bool>(
                "--timestamps",
                "Show timestamps.",
                "-t");
            Option<string?> until = CreateOption<string?>(
                "--until",
                "Show logs before a timestamp or relative duration.");
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            command.Options.Add(follow);
            command.Options.Add(since);
            command.Options.Add(tail);
            command.Options.Add(timestamps);
            command.Options.Add(until);
            command.Arguments.Add(container);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ContainerLogsAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetValue(follow),
                        parseResult.GetValue(since),
                        parseResult.GetValue(tail),
                        parseResult.GetValue(timestamps),
                        parseResult.GetValue(until),
                        cancellationToken));
            return command;
        }

        private static Command StatsCommand()
        {
            const string description = "Display resource usage statistics for containers.";
            Command command = new("stats", description);
            Option<bool> noStream = CreateOption<bool>(
                "--no-stream",
                "Disable streaming and return the first sample.");
            Argument<string[]> containers = OptionalArguments(
                "containers",
                "Container names or IDs. Omit to include running containers.");
            command.Options.Add(noStream);
            command.Arguments.Add(containers);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ContainerStatsAsync(
                        host,
                        context,
                        Values(parseResult.GetValue(containers)),
                        parseResult.GetValue(noStream),
                        cancellationToken));
            return command;
        }

        private static Command TopCommand()
        {
            const string description = "Display processes running in a container.";
            Command command = new("top", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Argument<string[]> processOptions = OptionalArguments(
                "ps-arguments",
                "Optional arguments passed to ps.");
            command.Arguments.Add(container);
            command.Arguments.Add(processOptions);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ContainerTopAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        string.Join(
                            ' ',
                            Values(parseResult.GetValue(processOptions))),
                        cancellationToken));
            command.TreatUnmatchedTokensAsErrors = false;
            return command;
        }

        private static Command PortCommand()
        {
            const string description = "List port mappings for a container.";
            Command command = new("port", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Argument<string> privatePort = RequiredArgument(
                "private-port",
                "Private container port and optional protocol.");
            command.Arguments.Add(container);
            command.Arguments.Add(privatePort);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ContainerPortAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetRequiredValue(privatePort),
                        cancellationToken));
            return command;
        }

        private static Command DiffCommand()
        {
            const string description = "Inspect filesystem changes in a container.";
            Command command = new("diff", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            command.Arguments.Add(container);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ContainerDiffAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        cancellationToken));
            return command;
        }

        private static Command AttachCommand()
        {
            const string description = "Attach local streams to a running container.";
            Command command = new("attach", description);
            Option<string?> detachKeys = CreateOption<string?>(
                "--detach-keys",
                "Override the detach key sequence.");
            Option<bool> noStdin = CreateOption<bool>(
                "--no-stdin",
                "Do not attach standard input.");
            Option<bool> logs = CreateOption<bool>(
                "--logs",
                "Include previous log output when attaching.");
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            command.Options.Add(detachKeys);
            command.Options.Add(noStdin);
            command.Options.Add(logs);
            command.Arguments.Add(container);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    AttachContainerAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        !parseResult.GetValue(noStdin),
                        parseResult.GetValue(logs),
                        parseResult.GetValue(detachKeys),
                        cancellationToken));
            return command;
        }

        private static Command ExportCommand()
        {
            const string description = "Export a container filesystem as a tar archive.";
            Command command = new("export", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            command.Arguments.Add(container);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ExportContainerAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        cancellationToken));
            return command;
        }

        private static Command CommitCommand()
        {
            const string description = "Create an image from a container's changes.";
            Command command = new("commit", description);
            Option<string[]> changes = CreateOption<string[]>(
                "--change",
                "Apply a supported Dockerfile CMD or ENV change.",
                "-c");
            Option<bool?> pause = CreateOption<bool?>(
                "--pause",
                "Pause the container during the commit.");
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Argument<string?> repository = OptionalArgument(
                "repository",
                "Optional repository and tag in repository:tag form.");
            command.Options.Add(changes);
            command.Options.Add(pause);
            command.Arguments.Add(container);
            command.Arguments.Add(repository);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    CommitContainerAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetValue(repository),
                        Values(parseResult.GetValue(changes)),
                        parseResult.GetValue(pause),
                        cancellationToken));
            return command;
        }

        private static Command CopyCommand()
        {
            const string description = "Copy files between a container and the local filesystem.";
            Command command = new("cp", description);
            Option<bool> archive = CreateOption<bool>(
                "--archive",
                "Preserve user and group information when possible.",
                "-a");
            Option<bool> noOverwrite = CreateOption<bool>(
                "--no-overwrite-dir-non-dir",
                "Do not overwrite a directory with a non-directory.");
            Argument<string> source = RequiredArgument(
                "source",
                "Local path, -, or CONTAINER:PATH.");
            Argument<string> destination = RequiredArgument(
                "destination",
                "Local path, -, or CONTAINER:PATH.");
            command.Options.Add(archive);
            command.Options.Add(noOverwrite);
            command.Arguments.Add(source);
            command.Arguments.Add(destination);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    CopyContainerPathAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(source),
                        parseResult.GetRequiredValue(destination),
                        parseResult.GetValue(archive),
                        parseResult.GetValue(noOverwrite),
                        cancellationToken));
            return command;
        }

        private static Command CheckpointCommand()
        {
            const string description = "Manage container checkpoints.";
            Command command = new("checkpoint", description);
            command.Subcommands.Add(CreateCheckpointCommand());
            command.Subcommands.Add(ListCheckpointsCommand());
            command.Subcommands.Add(RemoveCheckpointCommand());
            return command;
        }

        private static Command CreateCheckpointCommand()
        {
            const string description = "Create a checkpoint from a running container.";
            Command command = new("create", description);
            Option<bool> leaveRunning = CreateOption<bool>(
                "--leave-running",
                "Leave the container running after checkpointing.");
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Argument<string> checkpoint = RequiredArgument(
                "checkpoint",
                "Checkpoint identifier.");
            command.Options.Add(leaveRunning);
            command.Arguments.Add(container);
            command.Arguments.Add(checkpoint);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    CreateCheckpointAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetRequiredValue(checkpoint),
                        parseResult.GetValue(leaveRunning),
                        cancellationToken));
            return command;
        }

        private static Command ListCheckpointsCommand()
        {
            const string description = "List checkpoints for a container.";
            Command command = new("ls", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            command.Arguments.Add(container);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    ListCheckpointsAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        cancellationToken));
            return command;
        }

        private static Command RemoveCheckpointCommand()
        {
            const string description = "Remove a container checkpoint.";
            Command command = new("rm", description);
            Argument<string> container = RequiredArgument(
                "container",
                "Container name or ID.");
            Argument<string> checkpoint = RequiredArgument(
                "checkpoint",
                "Checkpoint identifier.");
            command.Arguments.Add(container);
            command.Arguments.Add(checkpoint);
            Handle(
                command,
                (parseResult, host, context, cancellationToken) =>
                    RemoveCheckpointAsync(
                        host,
                        context,
                        parseResult.GetRequiredValue(container),
                        parseResult.GetRequiredValue(checkpoint),
                        cancellationToken));
            return command;
        }

        private static void Handle(
            Command command,
            Func<ParseResult, string?, string?, CancellationToken, Task<int>> action)
        {
            command.TreatUnmatchedTokensAsErrors = true;
            Option<string?> host = CreateHostOption();
            Option<string?> context = CreateContextOption();
            command.Options.Add(host);
            command.Options.Add(context);
            command.SetAction(
                async (ParseResult parseResult, CancellationToken cancellationToken) =>
                {
                    CliInvocation.Apply(parseResult);
                    try
                    {
                        return await action(
                            parseResult,
                            parseResult.GetValue(host),
                            parseResult.GetValue(context),
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        CliConsole.Create().Error(FailureText(exception));
                        return 1;
                    }
                });
        }

        private static async Task<int> RunContainerAsync(
            string? host,
            string? context,
            CreateContainerRequest request,
            bool detached,
            string? detachKeys,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    CreateContainerResponse created = await client.Containers
                        .CreateContainerAsync(request.Parameters, token)
                        .ConfigureAwait(false);
                    WriteWarnings(console, created.Warnings);
                    if (detached)
                    {
                        await client.Containers.StartContainerAsync(
                            created.Id,
                            new ContainerStartParameters { DetachKeys = detachKeys },
                            token).ConfigureAwait(false);
                        console.WriteLine(created.Id);
                        return 0;
                    }

                    bool hasAttachedStream = request.AttachStandardInput
                        || request.AttachStandardOutput
                        || request.AttachStandardError;
                    if (!hasAttachedStream)
                    {
                        await client.Containers.StartContainerAsync(
                            created.Id,
                            new ContainerStartParameters { DetachKeys = detachKeys },
                            token).ConfigureAwait(false);
                        console.WriteLine(created.Id);
                        return 0;
                    }

                    await using DockerAttachment attached = await client.Containers
                        .AttachContainerAsync(
                            created.Id,
                            new ContainerAttachParameters
                            {
                                Stream = request.AttachStandardInput
                                    || request.AttachStandardOutput
                                    || request.AttachStandardError,
                                StandardInput = request.AttachStandardInput,
                                StandardOutput = request.AttachStandardOutput,
                                StandardError = request.AttachStandardError,
                                Logs = false,
                                DetachKeys = detachKeys,
                            },
                            token)
                        .ConfigureAwait(false);
                    await client.Containers.StartContainerAsync(
                        created.Id,
                        new ContainerStartParameters { DetachKeys = detachKeys },
                        token).ConfigureAwait(false);
                    await CopyAttachmentAsync(
                        attached,
                        request.AttachStandardInput,
                        request.Tty,
                        token).ConfigureAwait(false);
                    return await ContainerExitCodeAsync(client, created.Id, token)
                        .ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> CreateContainerAsync(
            string? host,
            string? context,
            CreateContainerRequest request,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    CreateContainerResponse created = await client.Containers
                        .CreateContainerAsync(request.Parameters, token)
                        .ConfigureAwait(false);
                    WriteWarnings(console, created.Warnings);
                    console.WriteLine(created.Id);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> StartContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            string? detachKeys,
            string? checkpoint,
            string? checkpointDirectory,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            ContainerStartParameters parameters = new()
            {
                DetachKeys = detachKeys,
                Checkpoint = checkpoint,
                CheckpointDirectory = checkpointDirectory,
            };
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await CliBatch.EachAsync(
                        console,
                        containers,
                        (container, itemToken) => client.Containers.StartContainerAsync(
                            container,
                            parameters,
                            itemToken),
                        token,
                        "failed to start containers: ").ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> StopContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            uint? time,
            string? signal,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerStopParameters parameters = new()
                    {
                        WaitBeforeKillSeconds = time,
                        Signal = signal,
                    };
                    return await CliBatch.EachAsync(
                        console,
                        containers,
                        (container, itemToken) => client.Containers.StopContainerAsync(
                            container,
                            parameters,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> RestartContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            uint? time,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerRestartParameters parameters = new()
                    {
                        WaitBeforeKillSeconds = time,
                    };
                    return await CliBatch.EachAsync(
                        console,
                        containers,
                        (container, itemToken) => client.Containers.RestartContainerAsync(
                            container,
                            parameters,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> RemoveContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            bool force,
            bool volumes,
            bool links,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerRemoveParameters parameters = new()
                    {
                        Force = force,
                        RemoveVolumes = volumes,
                        RemoveLinks = links,
                    };
                    return await CliBatch.EachAsync(
                        console,
                        containers,
                        (container, itemToken) => client.Containers.RemoveContainerAsync(
                            container,
                            parameters,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> RenameContainerAsync(
            string? host,
            string? context,
            string container,
            string name,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.Containers.RenameContainerAsync(
                        container,
                        name,
                        token).ConfigureAwait(false);
                    console.WriteLine(name);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> KillContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            string? signal,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerKillParameters parameters = new()
                    {
                        Signal = signal,
                    };
                    return await CliBatch.EachAsync(
                        console,
                        containers,
                        (container, itemToken) => client.Containers.KillContainerAsync(
                            container,
                            parameters,
                            itemToken),
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> PauseContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            bool pause,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    return await CliBatch.EachAsync(
                        console,
                        containers,
                        async (container, itemToken) =>
                        {
                            if (pause)
                            {
                                await client.Containers
                                    .PauseContainerAsync(container, itemToken)
                                    .ConfigureAwait(false);
                                return;
                            }

                            await client.Containers
                                .UnpauseContainerAsync(container, itemToken)
                                .ConfigureAwait(false);
                        },
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> WaitContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            string? condition,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerWaitParameters parameters = new()
                    {
                        Condition = condition,
                    };
                    foreach (string container in containers)
                    {
                        ContainerWaitResponse response = await client.Containers
                            .WaitContainerAsync(container, parameters, token)
                            .ConfigureAwait(false);
                        if (!string.IsNullOrWhiteSpace(response.Error?.Message))
                        {
                            console.Error(
                                CliFailures.DescribeMessage(response.Error.Message));
                            return 1;
                        }

                        int status = (int)Math.Clamp(response.StatusCode, 0, 255);
                        console.WriteLine(status.ToString(CultureInfo.InvariantCulture));
                    }

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> UpdateContainersAsync(
            string? host,
            string? context,
            IReadOnlyList<string> containers,
            long? cpuShares,
            string? memoryValue,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerUpdateParameters parameters = new()
                    {
                        CpuShares = cpuShares,
                        Memory = ParseBytes(memoryValue),
                    };
                    bool failed = false;
                    foreach (string container in containers)
                    {
                        try
                        {
                            ContainerUpdateResponse response = await client.Containers
                                .UpdateContainerAsync(container, parameters, token)
                                .ConfigureAwait(false);
                            foreach (string warning in response.Warnings)
                                console.Warning(warning);

                            console.WriteLine(container);
                        }
                        catch (DockerApiException exception)
                        {
                            console.Error(CliFailures.Describe(exception));
                            failed = true;
                        }
                    }

                    return failed ? 1 : 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ContainerLogsAsync(
            string? host,
            string? context,
            string container,
            bool follow,
            string? since,
            string? tail,
            bool timestamps,
            string? until,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerLogsParameters parameters = new()
                    {
                        Follow = follow,
                        StandardOutput = true,
                        StandardError = true,
                        Timestamps = timestamps,
                        Tail = ParseTail(tail),
                        Since = ParseLogTime(since),
                        Until = ParseLogTime(until),
                    };
                    await foreach (ContainerLogFrame frame in client.Containers
                        .GetLogsAsync(container, parameters, token)
                        .ConfigureAwait(false))
                    {
                        TextWriter writer = frame.Stream == ContainerLogSource.StandardError
                            ? console.Error
                            : console.Out;
                        writer.Write(Encoding.UTF8.GetString(frame.Payload.Span));
                        await writer.FlushAsync(token).ConfigureAwait(false);
                    }

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ContainerStatsAsync(
            string? host,
            string? context,
            IReadOnlyList<string> selectedContainers,
            bool noStream,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IReadOnlyList<string> containers = selectedContainers;
                    if (containers.Count == 0)
                    {
                        IList<ContainerListResponse> running = await client.Containers
                            .ListContainersAsync(
                                new ContainersListParameters { All = false },
                                token)
                            .ConfigureAwait(false);
                        containers = running.Select(container => container.Id).ToArray();
                    }

                    ContainerStatsParameters parameters = new()
                    {
                        Stream = !noStream,
                        OneShot = noStream,
                    };
                    if (containers.Count > 0)
                        DockerStats.WriteHeader(console);

                    object gate = new();
                    Task[] streams = containers
                        .Select(container => WriteStatsAsync(
                            client,
                            console,
                            container,
                            parameters,
                            gate,
                            token))
                        .ToArray();
                    await Task.WhenAll(streams).ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task WriteStatsAsync(
            DockerClient client,
            CliConsole console,
            string container,
            ContainerStatsParameters parameters,
            object gate,
            CancellationToken cancellationToken)
        {
            await foreach (ContainerStatsSample sample in client.GetStatsSamplesAsync(
                container,
                parameters,
                cancellationToken)
                .ConfigureAwait(false))
            {
                lock (gate)
                    DockerStats.WriteSample(console, sample);
            }
        }

        private static async Task<int> ContainerTopAsync(
            string? host,
            string? context,
            string container,
            string processOptions,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerProcessesResponse response = await client.Containers
                        .ListProcessesAsync(
                            container,
                            new ContainerProcessesParameters
                            {
                                PsArguments = string.IsNullOrWhiteSpace(processOptions)
                                    ? null
                                    : processOptions,
                            },
                            token)
                        .ConfigureAwait(false);
                    List<string[]> rows = response.Processes
                        .Select(process => process.ToArray())
                        .ToList();
                    DockerCliText.WriteTable(
                        console,
                        response.Titles,
                        rows);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ContainerPortAsync(
            string? host,
            string? context,
            string container,
            string privatePort,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ContainerInspectResponse inspected = await client.Containers
                        .InspectContainerAsync(container, cancellationToken: token)
                        .ConfigureAwait(false);
                    WritePorts(console, inspected, privatePort);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

#pragma warning disable SA1202 // Formatters stay next to their commands.
        /// <summary>
        /// Writes the published endpoints of one container port.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="inspected">The inspected container.</param>
        /// <param name="selectedPort">The <c>containerPort</c> to report on.</param>
        /// <remarks>
        /// A binding with no host address or port is skipped, so a port that is
        /// exposed but not published prints nothing rather than a half-written row.
        /// </remarks>
        internal static void WritePorts(
            CliConsole console,
            ContainerInspectResponse inspected,
            string selectedPort)
        {
            string normalized = NormalizePrivatePort(selectedPort);
            foreach ((string privatePort, IReadOnlyList<ContainerPortBinding>? bindings)
                in inspected.NetworkSettings.Ports.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                if (!string.Equals(privatePort, normalized, StringComparison.Ordinal))
                    continue;

                if (bindings is null)
                    continue;

                foreach (ContainerPortBinding binding in bindings)
                {
                    if (string.IsNullOrWhiteSpace(binding.HostPort))
                        continue;

                    console.WriteLine($"{privatePort} -> {HostEndpoint(binding)}");
                }
            }
        }

        /// <summary>
        /// Writes the <c>docker checkpoint ls</c> table.
        /// </summary>
        /// <param name="console">The console to write to.</param>
        /// <param name="checkpoints">The container's checkpoints.</param>
        internal static void WriteCheckpoints(
            CliConsole console,
            IEnumerable<ContainerCheckpointResponse> checkpoints)
        {
            List<string[]> rows = [];
            foreach (ContainerCheckpointResponse checkpoint in checkpoints)
                rows.Add([checkpoint.Name]);

            DockerCliText.WriteTable(console, ["CHECKPOINT NAME"], rows);
        }

        /// <summary>
        /// Returns the one letter <c>docker diff</c> prints for a change kind.
        /// </summary>
        /// <param name="kind">The Engine API change kind.</param>
        /// <returns>
        /// <c>C</c> for a change, <c>A</c> for an addition, <c>D</c> for a
        /// deletion, and <c>?</c> for a kind this build does not know. The last is
        /// deliberate: a daemon newer than this tool must not produce no output.
        /// </returns>
        internal static string DiffKind(int kind)
        {
            return kind switch
            {
                0 => "C",
                1 => "A",
                2 => "D",
                _ => "?",
            };
        }

        /// <summary>
        /// Runs the <c>cp</c> upload path with the daemon's inspect call replaced.
        /// </summary>
        /// <param name="source">The path on this machine to upload.</param>
        /// <param name="inspect">
        /// Stands in for the Engine inspect the real path makes, and receives the
        /// archive path that was staged.
        /// </param>
        /// <param name="cancellationToken">A token that cancels the copy.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        /// <remarks>
        /// Exists so a test can assert the archive that reaches the daemon without
        /// a daemon. The production path is unchanged: this forwards to it.
        /// </remarks>
        internal static Task WithUploadArchiveForTestAsync(
            string source,
            Func<string, Task> inspect,
            CancellationToken cancellationToken)
        {
            return WithUploadArchiveAsync(
                source,
                (archivePath, _) => inspect(archivePath),
                cancellationToken);
        }

        /// <summary>
        /// Extracts an archive the daemon returned, for a test.
        /// </summary>
        /// <param name="response">The daemon's archive response.</param>
        /// <param name="destination">The directory to extract into.</param>
        /// <param name="copyContents">Whether the archive's contents are lifted out of its root.</param>
        /// <param name="preserveIds">Whether numeric owners and modes are restored.</param>
        /// <param name="cancellationToken">A token that cancels the extraction.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        /// <remarks>
        /// The same body the <c>cp</c> command runs, reached without a daemon. The
        /// name says so, because a test seam that looks like production code is a
        /// seam somebody eventually wires into a command.
        /// </remarks>
        internal static Task ExtractArchiveForTest(
            ContainerArchiveResponse response,
            string destination,
            bool copyContents,
            bool preserveIds,
            CancellationToken cancellationToken)
        {
            return ExtractArchiveAsync(
                response,
                destination,
                copyContents,
                preserveIds,
                cancellationToken);
        }

        /// <summary>
        /// Returns the process exit code a <c>checkpoint</c> command should use.
        /// </summary>
        /// <param name="leaveRunning">Whether <c>--leave-running</c> was passed.</param>
        /// <returns>Zero when the container stays running, and one when it exits.</returns>
        internal static bool CheckpointExit(bool leaveRunning)
        {
            return !leaveRunning;
        }
#pragma warning restore SA1202

        private static async Task<int> ContainerDiffAsync(
            string? host,
            string? context,
            string container,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<ContainerFileSystemChangeResponse> changes = await client.Containers
                        .GetChangesAsync(container, token).ConfigureAwait(false);
                    foreach (ContainerFileSystemChangeResponse change in changes)
                        console.WriteLine($"{DiffKind(change.Kind)} {change.Path}");

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> AttachContainerAsync(
            string? host,
            string? context,
            string container,
            bool interactive,
            bool logs,
            string? detachKeys,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                CliConsole.Create(),
                host,
                context,
                async (client, token) =>
                {
                    ContainerInspectResponse inspected = await client.Containers
                        .InspectContainerAsync(container, cancellationToken: token)
                        .ConfigureAwait(false);
                    await using DockerAttachment attached = await client.Containers
                        .AttachContainerAsync(
                            container,
                            new ContainerAttachParameters
                            {
                                Stream = true,
                                StandardInput = interactive,
                                StandardOutput = true,
                                StandardError = true,
                                Logs = logs,
                                DetachKeys = detachKeys,
                            },
                            token)
                        .ConfigureAwait(false);
                    await CopyAttachmentAsync(
                        attached,
                        interactive,
                        inspected.Config.Tty,
                        token).ConfigureAwait(false);
                    return await ContainerExitCodeAsync(client, container, token)
                        .ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ExportContainerAsync(
            string? host,
            string? context,
            string container,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                CliConsole.Create(),
                host,
                context,
                async (client, token) =>
                {
                    await using Stream archive = await client.Containers
                        .ExportContainerAsync(container, token).ConfigureAwait(false);
                    await archive.CopyToAsync(
                        System.Console.OpenStandardOutput(),
                        token).ConfigureAwait(false);
                    await System.Console.OpenStandardOutput().FlushAsync(token)
                        .ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> CommitContainerAsync(
            string? host,
            string? context,
            string container,
            string? repository,
            IReadOnlyList<string> changes,
            bool? pause,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    ParseRepository(repository, out string? repo, out string? tag);
                    ImageCommitParameters parameters = new()
                    {
                        Container = container,
                        Repository = repo,
                        Tag = tag,
                        Pause = pause ?? true,
                        Configuration = CommitConfiguration(changes),
                    };
                    ImageCommitResponse response = await client.Images
                        .CommitContainerChangesAsync(parameters, token)
                        .ConfigureAwait(false);
                    console.WriteLine(response.Id);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> CopyContainerPathAsync(
            string? host,
            string? context,
            string source,
            string destination,
            bool archive,
            bool noOverwrite,
            CancellationToken cancellationToken)
        {
            return await RunAsync(
                CliConsole.Create(),
                host,
                context,
                async (client, token) =>
                {
                    bool sourceIsContainer = TryParseContainerPath(
                        source,
                        out string? sourceContainer,
                        out string? sourcePath);
                    bool destinationIsContainer = TryParseContainerPath(
                        destination,
                        out string? destinationContainer,
                        out string? destinationPath);
                    if (sourceIsContainer == destinationIsContainer)
                    {
                        throw new DockerConfigurationException(
                            "Copy requires exactly one container path.");
                    }

                    if (sourceIsContainer)
                    {
                        await CopyFromContainerAsync(
                            client,
                            sourceContainer!,
                            sourcePath!,
                            destination,
                            archive,
                            token).ConfigureAwait(false);
                    }
                    else
                    {
                        await CopyToContainerAsync(
                            client,
                            destinationContainer!,
                            destinationPath!,
                            source,
                            archive,
                            noOverwrite,
                            token).ConfigureAwait(false);
                    }

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task CopyFromContainerAsync(
            DockerClient client,
            string container,
            string source,
            string destination,
            bool archive,
            CancellationToken cancellationToken)
        {
            await using ContainerArchiveResponse response = await client.Containers
                .GetArchiveAsync(
                    container,
                    new ContainerArchiveParameters { Path = NormalizeContainerPath(source) },
                    cancellationToken).ConfigureAwait(false);
            if (destination == "-")
            {
                await response.Stream.CopyToAsync(
                    System.Console.OpenStandardOutput(),
                    cancellationToken).ConfigureAwait(false);
                await System.Console.OpenStandardOutput().FlushAsync(cancellationToken)
                    .ConfigureAwait(false);
                return;
            }

            await ExtractArchiveAsync(
                response,
                destination,
                source.EndsWith("/.", StringComparison.Ordinal),
                archive,
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task CopyToContainerAsync(
            DockerClient client,
            string container,
            string destination,
            string source,
            bool archive,
            bool noOverwrite,
            CancellationToken cancellationToken)
        {
            if (source == "-")
            {
                await client.Containers.ExtractArchiveAsync(
                    container,
                    new ContainerArchiveExtractParameters
                    {
                        Path = NormalizeContainerPath(destination),
                        CopyUserAndGroup = archive,
                        AllowOverwriteDirectoryWithFile = noOverwrite ? true : null,
                    },
                    System.Console.OpenStandardInput(),
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            await WithUploadArchiveAsync(
                source,
                async (archivePath, token) =>
                {
                    await using FileStream input = new(
                        archivePath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        bufferSize: 64 * 1024,
                        FileOptions.Asynchronous | FileOptions.SequentialScan);
                    await client.Containers.ExtractArchiveAsync(
                        container,
                        new ContainerArchiveExtractParameters
                        {
                            Path = NormalizeContainerPath(destination),
                            CopyUserAndGroup = archive,
                            AllowOverwriteDirectoryWithFile = noOverwrite ? true : null,
                        },
                        input,
                        token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task WithUploadArchiveAsync(
            string source,
            Func<string, CancellationToken, Task> upload,
            CancellationToken cancellationToken)
        {
            string archivePath = await CreateUploadArchiveAsync(
                source,
                cancellationToken).ConfigureAwait(false);
            try
            {
                await upload(archivePath, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                DeleteArchive(archivePath);
            }
        }

        private static async Task<int> CreateCheckpointAsync(
            string? host,
            string? context,
            string container,
            string checkpoint,
            bool leaveRunning,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.Containers.CreateCheckpointAsync(
                        container,
                        new ContainerCheckpointCreateParameters
                        {
                            Id = checkpoint,
                            Exit = CheckpointExit(leaveRunning),
                        },
                        token).ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ListCheckpointsAsync(
            string? host,
            string? context,
            string container,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    IList<ContainerCheckpointResponse> checkpoints = await client.Containers
                        .ListCheckpointsAsync(container, token).ConfigureAwait(false);
                    WriteCheckpoints(console, checkpoints);

                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> RemoveCheckpointAsync(
            string? host,
            string? context,
            string container,
            string checkpoint,
            CancellationToken cancellationToken)
        {
            CliConsole console = CliConsole.Create();
            return await RunAsync(
                console,
                host,
                context,
                async (client, token) =>
                {
                    await client.Containers.RemoveCheckpointAsync(
                        container,
                        checkpoint,
                        token).ConfigureAwait(false);
                    return 0;
                },
                cancellationToken).ConfigureAwait(false);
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
                return await action(client, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                console.Error(FailureText(exception));
                return 1;
            }
        }

        private static async Task CopyAttachmentAsync(
            DockerAttachment attached,
            bool interactive,
            bool tty,
            CancellationToken cancellationToken)
        {
            using TerminalRawMode? raw = interactive && tty
                ? TerminalRawMode.TryEnableStandardInput()
                : null;
            Stream? input = interactive
                ? System.Console.OpenStandardInput()
                : null;
            await AttachedCopy.CopyAsync(
                attached,
                input,
                System.Console.OpenStandardOutput(),
                System.Console.OpenStandardError(),
                cancellationToken).ConfigureAwait(false);
        }

        private static async Task<int> ContainerExitCodeAsync(
            DockerClient client,
            string container,
            CancellationToken cancellationToken)
        {
            ContainerInspectResponse inspected = await client.Containers
                .InspectContainerAsync(container, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (inspected.State is null)
                return 0;

            return (int)Math.Clamp(inspected.State.ExitCode, 0, 255);
        }

        private static void WriteWarnings(CliConsole console, IReadOnlyList<string> warnings)
        {
            foreach (string warning in warnings)
                console.Warning(warning);
        }

        private static string HostEndpoint(ContainerPortBinding binding)
        {
            string address = string.IsNullOrWhiteSpace(binding.HostIp)
                ? "0.0.0.0"
                : binding.HostIp;
            if (address.Contains(':', StringComparison.Ordinal))
                address = $"[{address}]";

            return $"{address}:{binding.HostPort}";
        }

        private static string NormalizePrivatePort(string value)
        {
            return value.Contains('/', StringComparison.Ordinal)
                ? value
                : value + "/tcp";
        }

        private static string FailureText(Exception exception)
            => CliFailures.Describe(exception);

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

        private static Argument<string[]> RequiredArguments(
            string name,
            string description)
        {
            Argument<string[]> argument = new(name)
            {
                Description = description,
                Arity = ArgumentArity.OneOrMore,
            };
            argument.Validators.Add(result =>
            {
                foreach (string value in Values(result.GetValue(argument)))
                {
                    if (!value.StartsWith('-'))
                        continue;

                    result.AddError($"Unrecognized option '{value}'.");
                    break;
                }
            });
            return argument;
        }

        private static Argument<string[]> OptionalArguments(
            string name,
            string description)
        {
            return new Argument<string[]>(name)
            {
                Description = description,
                Arity = ArgumentArity.ZeroOrMore,
            };
        }

        private static Option<T> CreateOption<T>(
            string name,
            string description,
            params string[] aliases)
        {
            if (!name.StartsWith("--", StringComparison.Ordinal))
            {
                return new Option<T>(name, aliases)
                {
                    Description = description,
                };
            }

            return new Option<T>(name[2..], [name, .. aliases])
            {
                Description = description,
            };
        }

        private static Option<string?> CreateHostOption()
        {
            return CreateOption<string?>(
                "--host",
                "Daemon socket to connect to.",
                "-H");
        }

        private static Option<string?> CreateContextOption()
        {
            return CreateOption<string?>(
                "--context",
                "Docker context name.");
        }

        private static void AddDockerHelpOption(Command command)
        {
            HelpOption help = new("--help", ["-?", "/h", "/?"]);
            command.Options.Add(help);
        }

        private static IReadOnlyList<T> Values<T>(T[]? values)
        {
            return values is null || values.Length == 0 ? [] : values;
        }

        private static int? ParseTail(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)
                || string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tail)
                || tail < 0)
            {
                throw new DockerConfigurationException(
                    "Log tail must be a non-negative integer or 'all'.");
            }

            return tail;
        }

        private static DateTimeOffset? ParseLogTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            if (double.TryParse(
                value,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out double unixSeconds)
                && !value.Any(char.IsAsciiLetter))
            {
                double milliseconds = unixSeconds * 1000.0;
                if (milliseconds < DateTimeOffset.MinValue.ToUnixTimeMilliseconds()
                    || milliseconds > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
                {
                    throw new DockerConfigurationException(
                        $"Log time '{value}' is outside the supported range.");
                }

                return DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds);
            }

            if (DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out DateTimeOffset timestamp))
            {
                return timestamp;
            }

            return DateTimeOffset.UtcNow - ParseDuration(value);
        }

        private static TimeSpan ParseDuration(string value)
        {
            int index = 0;
            double sign = 1;
            if (index < value.Length && value[index] is '+' or '-')
            {
                if (value[index] == '-')
                    sign = -1;

                index++;
            }

            double milliseconds = 0;
            bool found = false;
            while (index < value.Length)
            {
                int numberStart = index;
                if (value[index] is '+' or '-')
                    index++;

                int digitsStart = index;
                while (index < value.Length
                    && (char.IsAsciiDigit(value[index]) || value[index] == '.'))
                {
                    index++;
                }

                if (digitsStart == index
                    || !double.TryParse(
                        value[numberStart..index],
                        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,
                        out double number))
                {
                    throw InvalidDuration(value);
                }

                string suffix = DurationSuffix(value, index, out int suffixLength);
                milliseconds += number * DurationMilliseconds(suffix, value);
                found = true;
                index += suffixLength;
            }

            if (!found)
                throw InvalidDuration(value);

            milliseconds *= sign;
            if (milliseconds > TimeSpan.MaxValue.TotalMilliseconds
                || milliseconds < TimeSpan.MinValue.TotalMilliseconds)
            {
                throw new DockerConfigurationException("Duration is too large.");
            }

            return TimeSpan.FromMilliseconds(milliseconds);
        }

        private static string DurationSuffix(
            string value,
            int index,
            out int length)
        {
            string remaining = value[index..].ToLowerInvariant();
            if (remaining.StartsWith("ms", StringComparison.Ordinal))
            {
                length = 2;
                return "ms";
            }

            if (remaining.StartsWith("ns", StringComparison.Ordinal))
            {
                length = 2;
                return "ns";
            }

            if (remaining.StartsWith("us", StringComparison.Ordinal)
                || remaining.StartsWith('µ')
                || remaining.StartsWith('μ'))
            {
                length = 2;
                return "us";
            }

            if (remaining.StartsWith('h'))
            {
                length = 1;
                return "h";
            }

            if (remaining.StartsWith('m'))
            {
                length = 1;
                return "m";
            }

            if (remaining.StartsWith('s'))
            {
                length = 1;
                return "s";
            }

            throw InvalidDuration(value);
        }

        private static double DurationMilliseconds(string suffix, string original)
        {
            return suffix switch
            {
                "ns" => 0.000001,
                "us" or "µs" or "μs" => 0.001,
                "ms" => 1,
                "s" => 1000,
                "m" => 60_000,
                "h" => 3_600_000,
                "" => throw new DockerConfigurationException(
                    $"Duration '{original}' is missing a unit."),
                _ => throw InvalidDuration(original),
            };
        }

        private static DockerConfigurationException InvalidDuration(string value)
        {
            return new DockerConfigurationException($"Duration '{value}' is not valid.");
        }

        private static long? ParseDurationNanoseconds(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            double nanoseconds = ParseDuration(value).Ticks * 100.0;
            if (nanoseconds > long.MaxValue || nanoseconds < long.MinValue)
                throw new DockerConfigurationException("Duration is too large.");

            return (long)nanoseconds;
        }

        private static long? ParseBytes(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            ReadNumber(value, out double number, out string suffix);
            long multiplier = suffix switch
            {
                "" or "b" => 1,
                "k" or "kb" or "kib" => 1024,
                "m" or "mb" or "mib" => 1024L * 1024,
                "g" or "gb" or "gib" => 1024L * 1024 * 1024,
                "t" or "tb" or "tib" => 1024L * 1024 * 1024 * 1024,
                "p" or "pb" or "pib" => 1024L * 1024 * 1024 * 1024 * 1024,
                "e" or "eb" or "eib" => 1024L * 1024 * 1024 * 1024 * 1024 * 1024,
                _ => throw new DockerConfigurationException($"Invalid byte size '{value}'."),
            };

            double bytes = number * multiplier;
            if (bytes > long.MaxValue || bytes < long.MinValue)
                throw new DockerConfigurationException($"Byte size '{value}' is too large.");

            return (long)bytes;
        }

        private static long? ParseNanoCpus(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            ReadNumber(value, out double cpus, out string suffix);
            if (suffix.Length > 0)
                throw new DockerConfigurationException($"Invalid CPU value '{value}'.");

            double nanocpus = cpus * 1_000_000_000.0;
            if (nanocpus > long.MaxValue || nanocpus < long.MinValue)
                throw new DockerConfigurationException($"CPU value '{value}' is too large.");

            return (long)nanocpus;
        }

        private static void ReadNumber(
            string value,
            out double number,
            out string suffix)
        {
            int index = 0;
            if (index < value.Length && value[index] is '+' or '-')
                index++;

            while (index < value.Length
                && (char.IsAsciiDigit(value[index]) || value[index] == '.'))
            {
                index++;
            }

            string numberText = value[..index];
            if (numberText.Length == 0
                || !double.TryParse(
                    numberText,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out number))
            {
                throw new DockerConfigurationException($"Invalid numeric value '{value}'.");
            }

            suffix = value[index..].Trim().ToLowerInvariant();
        }

        private static ContainerHealthConfig? HealthConfiguration(
            bool disable,
            string? command,
            string? interval,
            string? timeout,
            string? startPeriod,
            string? startInterval,
            int? retries)
        {
            if (!disable
                && command is null
                && interval is null
                && timeout is null
                && startPeriod is null
                && startInterval is null
                && retries is null)
            {
                return null;
            }

            return new ContainerHealthConfig
            {
                Test = disable
                    ? ["NONE"]
                    : command is null
                        ? null
                        : ["CMD-SHELL", command],
                Interval = ParseDurationNanoseconds(interval),
                Timeout = ParseDurationNanoseconds(timeout),
                StartPeriod = ParseDurationNanoseconds(startPeriod),
                StartInterval = ParseDurationNanoseconds(startInterval),
                Retries = retries,
            };
        }

        private static ContainerRestartPolicy? RestartPolicy(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            string[] parts = value.Split(':', 2, StringSplitOptions.TrimEntries);
            string name = parts[0].ToLowerInvariant();
            if (name is "no" or "always" or "unless-stopped")
                return new ContainerRestartPolicy { Name = name };

            if (name == "on-failure")
            {
                if (parts.Length == 1)
                    return new ContainerRestartPolicy { Name = name };

                if (!int.TryParse(
                        parts[1],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int retries))
                {
                    throw new DockerConfigurationException(
                        $"Invalid restart retry count '{parts[1]}'.");
                }

                return new ContainerRestartPolicy
                {
                    Name = name,
                    MaximumRetryCount = retries,
                };
            }

            throw new DockerConfigurationException($"Invalid restart policy '{value}'.");
        }

        private static IReadOnlyList<string> AssignmentValues(
            IReadOnlyList<string> entries,
            bool environment)
        {
            List<string> values = new(entries.Count);
            foreach (string entry in entries)
            {
                int split = entry.IndexOf('=', StringComparison.Ordinal);
                if (split > 0)
                {
                    values.Add(entry);
                    continue;
                }

                if (environment)
                {
                    string resolved = Environment.GetEnvironmentVariable(entry) ?? string.Empty;
                    values.Add($"{entry}={resolved}");
                    continue;
                }

                values.Add(entry);
            }

            return values;
        }

        private static IReadOnlyDictionary<string, string> AssignmentMap(
            IReadOnlyList<string> entries)
        {
            Dictionary<string, string> values = new(StringComparer.Ordinal);
            foreach (string entry in entries)
            {
                int split = entry.IndexOf('=', StringComparison.Ordinal);
                if (split <= 0)
                {
                    throw new DockerConfigurationException(
                        $"Assignment '{entry}' must use key=value.");
                }

                values[entry[..split]] = entry[(split + 1)..];
            }

            return values;
        }

        private static IReadOnlyList<string> ExposedPortValues(
            IReadOnlyList<string> exposed,
            IReadOnlyList<string> published)
        {
            List<string> values = [.. exposed];
            foreach (string value in published)
                values.Add(ParsePublishedPort(value).key);

            return values;
        }

        private static IReadOnlyDictionary<string, object> ExposedPorts(
            IReadOnlyList<string> values)
        {
            Dictionary<string, object> ports = new(StringComparer.Ordinal);
            foreach (string value in values)
            {
                string port = NormalizePrivatePort(value);
                ports[port] = new Dictionary<string, object>();
            }

            return ports;
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<ContainerPortBinding>>
            PublishedPorts(IReadOnlyList<string> values)
        {
            Dictionary<string, List<ContainerPortBinding>> ports = new(StringComparer.Ordinal);
            foreach (string value in values)
            {
                (string key, ContainerPortBinding binding) = ParsePublishedPort(value);
                if (!ports.TryGetValue(key, out List<ContainerPortBinding>? bindings))
                {
                    bindings = [];
                    ports.Add(key, bindings);
                }

                bindings.Add(binding);
            }

            return ports.ToDictionary(
                item => item.Key,
                item => (IReadOnlyList<ContainerPortBinding>)item.Value,
                StringComparer.Ordinal);
        }

        private static (string key, ContainerPortBinding binding) ParsePublishedPort(
            string value)
        {
            string hostIp = string.Empty;
            string hostPort = string.Empty;
            string containerPort;
            if (value.StartsWith('['))
            {
                int close = value.IndexOf(']', StringComparison.Ordinal);
                if (close < 0)
                    throw new DockerConfigurationException($"Invalid published port '{value}'.");

                hostIp = value[1..close];
                string remainder = value[(close + 1)..];
                if (!remainder.StartsWith(':'))
                    throw new DockerConfigurationException($"Invalid published port '{value}'.");

                ReadHostMapping(
                    remainder[1..],
                    out _,
                    out hostPort,
                    out containerPort,
                    value);
            }
            else
            {
                ReadHostMapping(value, out hostIp, out hostPort, out containerPort, value);
            }

            if (!containerPort.Contains('/', StringComparison.Ordinal))
                containerPort += "/tcp";

            return (
                containerPort,
                new ContainerPortBinding
                {
                    HostIp = string.IsNullOrWhiteSpace(hostIp) ? null : hostIp,
                    HostPort = string.IsNullOrWhiteSpace(hostPort) ? null : hostPort,
                });
        }

        private static void ReadHostMapping(
            string value,
            out string hostIp,
            out string hostPort,
            out string containerPort,
            string original)
        {
            hostIp = string.Empty;
            hostPort = string.Empty;
            string[] parts = value.Split(':');
            switch (parts.Length)
            {
                case 1:
                    containerPort = parts[0];
                    return;
                case 2:
                    hostPort = parts[0];
                    containerPort = parts[1];
                    return;
                case 3:
                    hostIp = parts[0];
                    hostPort = parts[1];
                    containerPort = parts[2];
                    return;
                default:
                    throw new DockerConfigurationException(
                        $"Invalid published port '{original}'.");
            }
        }

        private static IReadOnlyList<ContainerDeviceMapping> Devices(
            IReadOnlyList<string> values)
        {
            List<ContainerDeviceMapping> devices = new(values.Count);
            foreach (string value in values)
            {
                string[] parts = value.Split(':', 3, StringSplitOptions.TrimEntries);
                devices.Add(new ContainerDeviceMapping
                {
                    PathOnHost = parts[0],
                    PathInContainer = parts.Length > 1 ? parts[1] : parts[0],
                    CgroupPermissions = parts.Length > 2 ? parts[2] : "rwm",
                });
            }

            return devices;
        }

        private static IReadOnlyList<ContainerDeviceRequest> Gpus(
            IReadOnlyList<string> values)
        {
            List<ContainerDeviceRequest> devices = new(values.Count);
            foreach (string value in values)
            {
                if (string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                    devices.Add(new ContainerDeviceRequest
                    {
                        Driver = "nvidia",
                        Count = -1,
                        Capabilities = [["gpu"]],
                    });
                    continue;
                }

                string[] ids = value.Split(',', StringSplitOptions.RemoveEmptyEntries);
                devices.Add(new ContainerDeviceRequest
                {
                    Driver = "nvidia",
                    DeviceIds = ids,
                    Capabilities = [["gpu"]],
                });
            }

            return devices;
        }

        private static IReadOnlyList<ContainerUlimit> Ulimits(
            IReadOnlyList<string> values)
        {
            List<ContainerUlimit> ulimits = new(values.Count);
            foreach (string value in values)
            {
                string[] assignment = value.Split('=', 2, StringSplitOptions.TrimEntries);
                if (assignment.Length != 2)
                {
                    throw new DockerConfigurationException(
                        $"Invalid ulimit '{value}'.");
                }

                string[] limits = assignment[1].Split(':', 2, StringSplitOptions.TrimEntries);
                if (!long.TryParse(
                        limits[0],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out long soft)
                    || (limits.Length > 1
                        && !long.TryParse(
                            limits[1],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out _)))
                {
                    throw new DockerConfigurationException(
                        $"Invalid ulimit '{value}'.");
                }

                long hard = soft;
                if (limits.Length > 1)
                {
                    long.TryParse(
                        limits[1],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out hard);
                }

                ulimits.Add(new ContainerUlimit
                {
                    Name = assignment[0],
                    Soft = soft,
                    Hard = hard,
                });
            }

            return ulimits;
        }

        private static IReadOnlyDictionary<string, string> Tmpfs(
            IReadOnlyList<string> values)
        {
            Dictionary<string, string> mounts = new(StringComparer.Ordinal);
            foreach (string value in values)
            {
                string[] parts = value.Split(':', 2, StringSplitOptions.TrimEntries);
                if (string.IsNullOrWhiteSpace(parts[0]))
                    throw new DockerConfigurationException($"Invalid tmpfs mount '{value}'.");

                mounts[parts[0]] = parts.Length > 1 ? parts[1] : string.Empty;
            }

            return mounts;
        }

        private static ImageCommitConfiguration? CommitConfiguration(
            IReadOnlyList<string> changes)
        {
            if (changes.Count == 0)
                return null;

            IReadOnlyList<string>? command = null;
            List<string>? environment = null;
            foreach (string change in changes)
            {
                ReadCommitChange(change, ref command, ref environment);
            }

            return new ImageCommitConfiguration
            {
                Command = command,
                Environment = environment,
            };
        }

        private static void ReadCommitChange(
            string value,
            ref IReadOnlyList<string>? command,
            ref List<string>? environment)
        {
            string[] parts = value.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
            if (!string.Equals(parts[0], "CMD", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(parts[0], "ENV", StringComparison.OrdinalIgnoreCase))
            {
                throw new DockerConfigurationException(
                    "Commit changes support only CMD and ENV.");
            }

            if (parts.Length != 2)
                throw new DockerConfigurationException($"Invalid commit change '{value}'.");

            if (string.Equals(parts[0], "CMD", StringComparison.OrdinalIgnoreCase))
            {
                command = ParseCommand(parts[1]);
                return;
            }

            environment ??= [];
            environment.Add(parts[1]);
        }

        private static IReadOnlyList<string> ParseCommand(string value)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(value);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                    throw new DockerConfigurationException("CMD must be a JSON array.");

                return document.RootElement
                    .EnumerateArray()
                    .Select(item => item.GetString() ?? string.Empty)
                    .ToArray();
            }
            catch (JsonException)
            {
                return [value];
            }
        }

        private static void ParseRepository(
            string? value,
            out string? repository,
            out string? tag)
        {
            repository = null;
            tag = null;
            if (string.IsNullOrWhiteSpace(value))
                return;

            int colon = value.LastIndexOf(':');
            int slash = value.LastIndexOf('/');
            if (colon > slash)
            {
                repository = value[..colon];
                tag = value[(colon + 1)..];
                return;
            }

            repository = value;
        }

        private static bool TryParseContainerPath(
            string value,
            out string container,
            out string path)
        {
            container = string.Empty;
            path = string.Empty;
            if (Path.IsPathRooted(value)
                || value.StartsWith("./", StringComparison.Ordinal)
                || value.StartsWith("../", StringComparison.Ordinal))
            {
                return false;
            }

            int separator = value.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0 || separator == value.Length - 1)
                return false;

            container = value[..separator];
            path = value[(separator + 1)..];
            return true;
        }

        private static string NormalizeContainerPath(string value)
        {
            string normalized = value.Replace('\\', '/').TrimStart('/');
            return "/" + normalized;
        }

        private static async Task<string> CreateUploadArchiveAsync(
            string source,
            CancellationToken cancellationToken)
        {
            string archivePath = Path.Combine(
                Path.GetTempPath(),
                $"ndocker-cp-{Guid.NewGuid():N}.tar");
            try
            {
                await using FileStream output = new(
                    archivePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 64 * 1024,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                bool copyContents = source.EndsWith("/.", StringComparison.Ordinal);
                string fullPath = Path.GetFullPath(
                    copyContents ? source[..^2] : source);
                await using TarWriter writer = new(
                    output,
                    TarEntryFormat.Pax,
                    leaveOpen: true);
                if (File.Exists(fullPath))
                {
                    await AddFileAsync(
                        writer,
                        fullPath,
                        Path.GetFileName(fullPath),
                        cancellationToken).ConfigureAwait(false);
                }
                else if (Directory.Exists(fullPath))
                {
                    await AddDirectoryAsync(
                        writer,
                        fullPath,
                        copyContents ? null : Path.GetFileName(fullPath),
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    throw new FileNotFoundException("Local copy source was not found.", source);
                }

                return archivePath;
            }
            catch
            {
                DeleteArchive(archivePath);
                throw;
            }
        }

        private static async Task AddDirectoryAsync(
            TarWriter writer,
            string path,
            string? archiveName,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DirectoryInfo directory = new(path);
            if (archiveName is not null)
            {
                PaxTarEntry entry = new(TarEntryType.Directory, ArchivePath(archiveName))
                {
                    ModificationTime = directory.LastWriteTimeUtc,
                    Mode = ReadUnixMode(directory.FullName),
                };
                await writer.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
            }

            foreach (FileSystemInfo item in directory
                .EnumerateFileSystemInfos()
                .OrderBy(item => item.Name, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string name = archiveName is null
                    ? item.Name
                    : $"{archiveName}/{item.Name}";
                if (item is DirectoryInfo child)
                {
                    if (child.LinkTarget is not null)
                    {
                        await AddSymbolicLinkAsync(writer, child, name, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await AddDirectoryAsync(writer, child.FullName, name, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
                else if (item is FileInfo file)
                {
                    if (file.LinkTarget is not null)
                    {
                        await AddSymbolicLinkAsync(writer, file, name, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await AddFileAsync(writer, file.FullName, name, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
            }
        }

        private static async Task AddFileAsync(
            TarWriter writer,
            string path,
            string archiveName,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileInfo file = new(path);
            await using FileStream input = file.OpenRead();
            PaxTarEntry entry = new(TarEntryType.RegularFile, ArchivePath(archiveName))
            {
                DataStream = input,
                ModificationTime = file.LastWriteTimeUtc,
                Mode = ReadUnixMode(file.FullName),
            };
            await writer.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
        }

        private static async Task AddSymbolicLinkAsync(
            TarWriter writer,
            FileSystemInfo link,
            string archiveName,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PaxTarEntry entry = new(TarEntryType.SymbolicLink, ArchivePath(archiveName))
            {
                LinkName = link.LinkTarget
                    ?? throw new DockerConfigurationException(
                        "Copy source symbolic link has no target."),
                ModificationTime = link.LastWriteTimeUtc,
            };
            await writer.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
        }

        private static void DeleteArchive(string archivePath)
        {
            try
            {
                File.Delete(archivePath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static string ArchivePath(string value)
        {
            string normalized = value.Replace('\\', '/').TrimStart('/');
            if (normalized.Length == 0
                || normalized == "."
                || normalized == ".."
                || normalized.StartsWith("../", StringComparison.Ordinal))
            {
                throw new DockerConfigurationException("Copy archive path is invalid.");
            }

            return normalized;
        }

        private static async Task ExtractArchiveAsync(
            ContainerArchiveResponse response,
            string destination,
            bool copyContents,
            bool preserveIds,
            CancellationToken cancellationToken)
        {
            bool sourceIsDirectory = (response.Stat.Mode & 0xF000) == 0x4000;
            bool destinationIsDirectory = Directory.Exists(destination);
            bool destinationIsFile = File.Exists(destination);
            string fullDestination = Path.GetFullPath(destination);
            if (sourceIsDirectory && destinationIsFile)
            {
                throw new DockerConfigurationException(
                    "Cannot copy a directory to a file.");
            }

            if (!destinationIsDirectory
                && !destinationIsFile
                && (destination.EndsWith(Path.DirectorySeparatorChar)
                    || destination.EndsWith(Path.AltDirectorySeparatorChar)))
            {
                throw new DockerConfigurationException(
                    "Copy destination directory does not exist.");
            }

            string root = destinationIsDirectory
                ? fullDestination
                : Path.GetDirectoryName(fullDestination)!;
            bool stripTopLevel = !destinationIsDirectory
                || (sourceIsDirectory && copyContents);
            string? singleFileTarget = sourceIsDirectory || destinationIsDirectory
                ? null
                : fullDestination;
            if (sourceIsDirectory && !destinationIsDirectory)
                Directory.CreateDirectory(root);

            using TarReader reader = new(response.Stream, leaveOpen: true);
            while (reader.GetNextEntry(copyData: false) is TarEntry entry)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string relative = entry.Name.Replace('\\', '/');
                if (stripTopLevel)
                {
                    string archiveRoot = response.Stat.Name.Trim('/');
                    string prefix = archiveRoot + "/";
                    if (!relative.StartsWith(prefix, StringComparison.Ordinal))
                        continue;

                    relative = relative[prefix.Length..];
                }

                string target;
                if (relative.Length == 0)
                {
                    if (singleFileTarget is null)
                        continue;

                    target = singleFileTarget;
                }
                else
                {
                    target = SafeArchivePath(root, relative);
                }

                EnsureNoLinkedParents(root, target);
                if (entry.EntryType is TarEntryType.Directory)
                {
                    Directory.CreateDirectory(target);
                    ApplyUnixMode(target, entry.Mode);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (entry.EntryType is TarEntryType.RegularFile)
                {
                    await using FileStream output = new(
                        target,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None);
                    if (entry.DataStream is not null)
                    {
                        await entry.DataStream.CopyToAsync(output, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                    ApplyUnixMode(target, entry.Mode);
                    continue;
                }

                if (entry.EntryType is TarEntryType.SymbolicLink)
                {
                    File.CreateSymbolicLink(target, entry.LinkName);
                    continue;
                }

                throw new DockerConfigurationException(
                    $"Unsupported tar entry type '{entry.EntryType}'.");
            }

            if (preserveIds && response.Stream.CanSeek)
            {
                response.Stream.Position = 0;
            }
        }

        private static string SafeArchivePath(string root, string relative)
        {
            string target = Path.GetFullPath(Path.Combine(root, relative));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!target.StartsWith(prefix, StringComparison.Ordinal))
                throw new DockerConfigurationException("Copy archive path escapes the destination.");

            return target;
        }

        private static void EnsureNoLinkedParents(string root, string? directory)
        {
            string? current = directory;
            while (current is not null && current.StartsWith(root, StringComparison.Ordinal))
            {
                FileSystemInfo info = Directory.Exists(current)
                    ? new DirectoryInfo(current)
                    : new FileInfo(current);
                if (info.LinkTarget is not null)
                {
                    throw new DockerConfigurationException(
                        "Copy destination contains a symbolic link.");
                }

                if (current == root)
                    break;

                current = Path.GetDirectoryName(current);
            }
        }

        private static UnixFileMode ReadUnixMode(string path)
        {
            if (OperatingSystem.IsWindows())
                return default;

            return File.GetUnixFileMode(path);
        }

        private static void ApplyUnixMode(string path, UnixFileMode? mode)
        {
            if (!mode.HasValue || OperatingSystem.IsWindows())
                return;

            try
            {
                File.SetUnixFileMode(path, mode.Value);
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (PlatformNotSupportedException)
            {
            }
        }

        private sealed record CreateContainerRequest(
            CreateContainerParameters Parameters,
            bool AttachStandardInput,
            bool AttachStandardOutput,
            bool AttachStandardError,
            bool Tty);

        private sealed class CreateInputs
        {
            public CreateInputs()
            {
                this.Image = RequiredArgument("image", "Image to create the container from.");
                this.Image.Validators.Add(result =>
                {
                    string? image = result.GetValue(this.Image);
                    if (image?.StartsWith('-') == true)
                        result.AddError($"Unrecognized option '{image}'.");
                });
                this.ContainerCommand = new Argument<string[]>("command")
                {
                    Description = "Command and arguments.",
                    Arity = ArgumentArity.ZeroOrMore,
                };
                this.Platform = CreateOption<string?>("--platform", "Target platform.");
                this.Name = CreateOption<string?>("--name", "Container name.");
                this.Interactive = CreateOption<bool>(
                    "--interactive",
                    "Keep standard input open.",
                    "-i");
                this.Attach = CreateOption<string[]>(
                    "--attach",
                    "Attach stdout, stderr, or stdin.",
                    "-a");
                this.Tty = CreateOption<bool>("--tty", "Allocate a pseudo-TTY.", "-t");
                this.User = CreateOption<string?>("--user", "User to run as.", "-u");
                this.WorkingDirectory = CreateOption<string?>(
                    "--workdir",
                    "Working directory inside the container.",
                    "-w");
                this.Entrypoint = CreateOption<string?>(
                    "--entrypoint",
                    "Override the image entrypoint.");
                this.Environment = CreateOption<string[]>(
                    "--env",
                    "Environment variable in NAME=VALUE form.",
                    "-e");
                this.Labels = CreateOption<string[]>(
                    "--label",
                    "Container label in key=value form.",
                    "-l");
                this.Hostname = CreateOption<string?>(
                    "--hostname",
                    "Container hostname.",
                    "-h");
                this.Domainname = CreateOption<string?>(
                    "--domainname",
                    "Container NIS domain name.");
                this.MacAddress = CreateOption<string?>(
                    "--mac-address",
                    "Container MAC address.");
                this.Expose = CreateOption<string[]>(
                    "--expose",
                    "Expose a container port.");
                this.Publish = CreateOption<string[]>(
                    "--publish",
                    "Publish a container port.",
                    "-p");
                this.Volume = CreateOption<string[]>(
                    "--volume",
                    "Bind or named volume mount.",
                    "-v");
                this.Tmpfs = CreateOption<string[]>(
                    "--tmpfs",
                    "Temporary filesystem mount.");
                this.ReadOnly = CreateOption<bool>(
                    "--read-only",
                    "Use a read-only root filesystem.");
                this.Privileged = CreateOption<bool>(
                    "--privileged",
                    "Give extended privileges to the container.");
                this.CapAdd = CreateOption<string[]>(
                    "--cap-add",
                    "Add a Linux capability.");
                this.CapDrop = CreateOption<string[]>(
                    "--cap-drop",
                    "Drop a Linux capability.");
                this.Device = CreateOption<string[]>(
                    "--device",
                    "Host device mapping.");
                this.Gpus = CreateOption<string[]>(
                    "--gpus",
                    "GPU request.");
                this.Dns = CreateOption<string[]>("--dns", "Custom DNS server.");
                this.DnsOptions = CreateOption<string[]>(
                    "--dns-option",
                    "DNS resolver option.");
                this.DnsSearch = CreateOption<string[]>(
                    "--dns-search",
                    "DNS search domain.");
                this.ExtraHosts = CreateOption<string[]>(
                    "--add-host",
                    "Custom host-to-IP mapping.");
                this.Network = CreateOption<string?>(
                    "--network",
                    "Network mode.",
                    "--net");
                this.StopSignal = CreateOption<string?>(
                    "--stop-signal",
                    "Signal used to stop the container.");
                this.StopTimeout = CreateOption<int?>(
                    "--stop-timeout",
                    "Container stop timeout in seconds.");
                this.Restart = CreateOption<string?>(
                    "--restart",
                    "Container restart policy.");
                this.Init = CreateOption<bool>("--init", "Run an init process.");
                this.OomKillDisable = CreateOption<bool>(
                    "--oom-kill-disable",
                    "Disable the out-of-memory killer.");
                this.OomScoreAdj = CreateOption<int?>(
                    "--oom-score-adj",
                    "Out-of-memory score adjustment.");
                this.Memory = CreateOption<string?>(
                    "--memory",
                    "Memory limit with an optional binary unit suffix.",
                    "-m");
                this.MemoryReservation = CreateOption<string?>(
                    "--memory-reservation",
                    "Memory reservation with an optional binary unit suffix.");
                this.Cpus = CreateOption<string?>("--cpus", "Number of CPUs.");
                this.CpuPeriod = CreateOption<long?>(
                    "--cpu-period",
                    "CFS CPU period in microseconds.");
                this.CpuQuota = CreateOption<long?>(
                    "--cpu-quota",
                    "CFS CPU quota in microseconds.");
                this.CpuShares = CreateOption<long?>(
                    "--cpu-shares",
                    "Relative CPU weight.",
                    "-c");
                this.CpusetCpus = CreateOption<string?>(
                    "--cpuset-cpus",
                    "CPUs on which execution is allowed.");
                this.PidsLimit = CreateOption<long?>(
                    "--pids-limit",
                    "Maximum process and thread count.");
                this.ShmSize = CreateOption<string?>(
                    "--shm-size",
                    "Size of /dev/shm with an optional binary unit suffix.");
                this.Ulimits = CreateOption<string[]>(
                    "--ulimit",
                    "Ulimit in name=soft[:hard] form.");
                this.Sysctls = CreateOption<string[]>(
                    "--sysctl",
                    "Kernel parameter in key=value form.");
                this.SecurityOptions = CreateOption<string[]>(
                    "--security-opt",
                    "Security option.");
                this.Runtime = CreateOption<string?>("--runtime", "OCI runtime.");
                this.Isolation = CreateOption<string?>(
                    "--isolation",
                    "Container isolation technology.");
                this.Ipc = CreateOption<string?>("--ipc", "IPC namespace mode.");
                this.Pid = CreateOption<string?>("--pid", "PID namespace mode.");
                this.Uts = CreateOption<string?>("--uts", "UTS namespace mode.");
                this.UserNamespace = CreateOption<string?>(
                    "--userns",
                    "User namespace mode.");
                this.GroupAdd = CreateOption<string[]>(
                    "--group-add",
                    "Additional group ID or name.");
                this.LogDriver = CreateOption<string?>(
                    "--log-driver",
                    "Container log driver.");
                this.LogOptions = CreateOption<string[]>(
                    "--log-opt",
                    "Log driver option in key=value form.");
                this.VolumesFrom = CreateOption<string[]>(
                    "--volumes-from",
                    "Container whose volumes are reused.");
                this.Umask = CreateOption<string?>("--umask", "Initial container umask.");
                this.HealthCommand = CreateOption<string?>(
                    "--health-cmd",
                    "Command to run as a health check.");
                this.HealthInterval = CreateOption<string?>(
                    "--health-interval",
                    "Time between health checks.");
                this.HealthTimeout = CreateOption<string?>(
                    "--health-timeout",
                    "Maximum health-check duration.");
                this.HealthStartPeriod = CreateOption<string?>(
                    "--health-start-period",
                    "Health-check start period.");
                this.HealthStartInterval = CreateOption<string?>(
                    "--health-start-interval",
                    "Time between checks during the start period.");
                this.HealthRetries = CreateOption<int?>(
                    "--health-retries",
                    "Failures required to report unhealthy.");
                this.NoHealthcheck = CreateOption<bool>(
                    "--no-healthcheck",
                    "Disable the image health check.");
            }

            public Argument<string> Image
            {
                get;
            }

            public Argument<string[]> ContainerCommand
            {
                get;
            }

            public Option<string?> Platform
            {
                get;
            }

            public Option<string?> Name
            {
                get;
            }

            public Option<bool> Interactive
            {
                get;
            }

            public Option<string[]> Attach
            {
                get;
            }

            public Option<bool> Tty
            {
                get;
            }

            public Option<string?> User
            {
                get;
            }

            public Option<string?> WorkingDirectory
            {
                get;
            }

            public Option<string?> Entrypoint
            {
                get;
            }

            public Option<string[]> Environment
            {
                get;
            }

            public Option<string[]> Labels
            {
                get;
            }

            public Option<string?> Hostname
            {
                get;
            }

            public Option<string?> Domainname
            {
                get;
            }

            public Option<string?> MacAddress
            {
                get;
            }

            public Option<string[]> Expose
            {
                get;
            }

            public Option<string[]> Publish
            {
                get;
            }

            public Option<string[]> Volume
            {
                get;
            }

            public Option<string[]> Tmpfs
            {
                get;
            }

            public Option<bool> ReadOnly
            {
                get;
            }

            public Option<bool> Privileged
            {
                get;
            }

            public Option<string[]> CapAdd
            {
                get;
            }

            public Option<string[]> CapDrop
            {
                get;
            }

            public Option<string[]> Device
            {
                get;
            }

            public Option<string[]> Gpus
            {
                get;
            }

            public Option<string[]> Dns
            {
                get;
            }

            public Option<string[]> DnsOptions
            {
                get;
            }

            public Option<string[]> DnsSearch
            {
                get;
            }

            public Option<string[]> ExtraHosts
            {
                get;
            }

            public Option<string?> Network
            {
                get;
            }

            public Option<string?> StopSignal
            {
                get;
            }

            public Option<int?> StopTimeout
            {
                get;
            }

            public Option<string?> Restart
            {
                get;
            }

            public Option<bool> Init
            {
                get;
            }

            public Option<bool> OomKillDisable
            {
                get;
            }

            public Option<int?> OomScoreAdj
            {
                get;
            }

            public Option<string?> Memory
            {
                get;
            }

            public Option<string?> MemoryReservation
            {
                get;
            }

            public Option<string?> Cpus
            {
                get;
            }

            public Option<long?> CpuPeriod
            {
                get;
            }

            public Option<long?> CpuQuota
            {
                get;
            }

            public Option<long?> CpuShares
            {
                get;
            }

            public Option<string?> CpusetCpus
            {
                get;
            }

            public Option<long?> PidsLimit
            {
                get;
            }

            public Option<string?> ShmSize
            {
                get;
            }

            public Option<string[]> Ulimits
            {
                get;
            }

            public Option<string[]> Sysctls
            {
                get;
            }

            public Option<string[]> SecurityOptions
            {
                get;
            }

            public Option<string?> Runtime
            {
                get;
            }

            public Option<string?> Isolation
            {
                get;
            }

            public Option<string?> Ipc
            {
                get;
            }

            public Option<string?> Pid
            {
                get;
            }

            public Option<string?> Uts
            {
                get;
            }

            public Option<string?> UserNamespace
            {
                get;
            }

            public Option<string[]> GroupAdd
            {
                get;
            }

            public Option<string?> LogDriver
            {
                get;
            }

            public Option<string[]> LogOptions
            {
                get;
            }

            public Option<string[]> VolumesFrom
            {
                get;
            }

            public Option<string?> Umask
            {
                get;
            }

            public Option<string?> HealthCommand
            {
                get;
            }

            public Option<string?> HealthInterval
            {
                get;
            }

            public Option<string?> HealthTimeout
            {
                get;
            }

            public Option<string?> HealthStartPeriod
            {
                get;
            }

            public Option<string?> HealthStartInterval
            {
                get;
            }

            public Option<int?> HealthRetries
            {
                get;
            }

            public Option<bool> NoHealthcheck
            {
                get;
            }

            public void AddTo(Command command)
            {
                command.Options.Add(this.Platform);
                command.Options.Add(this.Name);
                command.Options.Add(this.Interactive);
                if (command.Name == "run")
                    command.Options.Add(this.Attach);

                command.Options.Add(this.Tty);
                command.Options.Add(this.User);
                command.Options.Add(this.WorkingDirectory);
                command.Options.Add(this.Entrypoint);
                command.Options.Add(this.Environment);
                command.Options.Add(this.Labels);
                command.Options.Add(this.Hostname);
                command.Options.Add(this.Domainname);
                command.Options.Add(this.MacAddress);
                command.Options.Add(this.Expose);
                command.Options.Add(this.Publish);
                command.Options.Add(this.Volume);
                command.Options.Add(this.Tmpfs);
                command.Options.Add(this.ReadOnly);
                command.Options.Add(this.Privileged);
                command.Options.Add(this.CapAdd);
                command.Options.Add(this.CapDrop);
                command.Options.Add(this.Device);
                command.Options.Add(this.Gpus);
                command.Options.Add(this.Dns);
                command.Options.Add(this.DnsOptions);
                command.Options.Add(this.DnsSearch);
                command.Options.Add(this.ExtraHosts);
                command.Options.Add(this.Network);
                command.Options.Add(this.StopSignal);
                command.Options.Add(this.StopTimeout);
                command.Options.Add(this.Restart);
                command.Options.Add(this.Init);
                command.Options.Add(this.OomKillDisable);
                command.Options.Add(this.OomScoreAdj);
                command.Options.Add(this.Memory);
                command.Options.Add(this.MemoryReservation);
                command.Options.Add(this.Cpus);
                command.Options.Add(this.CpuPeriod);
                command.Options.Add(this.CpuQuota);
                command.Options.Add(this.CpuShares);
                command.Options.Add(this.CpusetCpus);
                command.Options.Add(this.PidsLimit);
                command.Options.Add(this.ShmSize);
                command.Options.Add(this.Ulimits);
                command.Options.Add(this.Sysctls);
                command.Options.Add(this.SecurityOptions);
                command.Options.Add(this.Runtime);
                command.Options.Add(this.Isolation);
                command.Options.Add(this.Ipc);
                command.Options.Add(this.Pid);
                command.Options.Add(this.Uts);
                command.Options.Add(this.UserNamespace);
                command.Options.Add(this.GroupAdd);
                command.Options.Add(this.LogDriver);
                command.Options.Add(this.LogOptions);
                command.Options.Add(this.VolumesFrom);
                command.Options.Add(this.Umask);
                command.Options.Add(this.HealthCommand);
                command.Options.Add(this.HealthInterval);
                command.Options.Add(this.HealthTimeout);
                command.Options.Add(this.HealthStartPeriod);
                command.Options.Add(this.HealthStartInterval);
                command.Options.Add(this.HealthRetries);
                command.Options.Add(this.NoHealthcheck);
                command.Arguments.Add(this.Image);
                command.Arguments.Add(this.ContainerCommand);
            }

            public CreateContainerRequest Read(
                ParseResult parseResult,
                bool detached = false)
            {
                List<string> environment = new(Values(
                    parseResult.GetValue(this.Environment)));

                List<string> labels = new(Values(parseResult.GetValue(this.Labels)));

                IReadOnlyList<string> expose = Values(parseResult.GetValue(this.Expose));
                IReadOnlyList<string> publish = Values(parseResult.GetValue(this.Publish));
                List<string> binds = new(Values(parseResult.GetValue(this.Volume)));
                Dictionary<string, string> tmpfs = new(
                    Tmpfs(Values(parseResult.GetValue(this.Tmpfs))),
                    StringComparer.Ordinal);
                IReadOnlyList<string> capAdd = Values(parseResult.GetValue(this.CapAdd));
                IReadOnlyList<string> capDrop = Values(parseResult.GetValue(this.CapDrop));
                IReadOnlyList<string> devices = Values(parseResult.GetValue(this.Device));
                IReadOnlyList<string> gpus = Values(parseResult.GetValue(this.Gpus));
                IReadOnlyList<string> dns = Values(parseResult.GetValue(this.Dns));
                IReadOnlyList<string> dnsOptions = Values(
                    parseResult.GetValue(this.DnsOptions));
                IReadOnlyList<string> dnsSearch = Values(
                    parseResult.GetValue(this.DnsSearch));
                IReadOnlyList<string> extraHosts = Values(
                    parseResult.GetValue(this.ExtraHosts));
                IReadOnlyList<string> groupAdd = Values(
                    parseResult.GetValue(this.GroupAdd));
                IReadOnlyList<string> volumesFrom = Values(
                    parseResult.GetValue(this.VolumesFrom));
                IReadOnlyList<string> securityOptions = Values(
                    parseResult.GetValue(this.SecurityOptions));
                IReadOnlyList<string> ulimits = Values(
                    parseResult.GetValue(this.Ulimits));
                IReadOnlyDictionary<string, string> sysctls = AssignmentMap(Values(
                    parseResult.GetValue(this.Sysctls)));
                IReadOnlyDictionary<string, string> logOptions = AssignmentMap(Values(
                    parseResult.GetValue(this.LogOptions)));
                ContainerRestartPolicy? restart = RestartPolicy(
                    parseResult.GetValue(this.Restart));
                ContainerLogConfig? logConfig = CreateLogConfig(
                    parseResult.GetValue(this.LogDriver),
                    logOptions);
                ContainerHostConfig? hostConfig = CreateHostConfig(
                    binds,
                    publish,
                    parseResult.GetValue(this.Umask),
                    parseResult.GetValue(this.Privileged),
                    dns,
                    restart,
                    devices,
                    extraHosts,
                    capAdd,
                    capDrop,
                    parseResult.GetValue(this.ReadOnly),
                    parseResult.GetValue(this.Init),
                    ParseBytes(parseResult.GetValue(this.ShmSize)),
                    parseResult.GetValue(this.StopTimeout),
                    tmpfs,
                    ulimits,
                    groupAdd,
                    sysctls,
                    securityOptions,
                    dnsSearch,
                    logConfig,
                    parseResult.GetValue(this.Network),
                    parseResult.GetValue(this.Ipc),
                    parseResult.GetValue(this.Pid),
                    parseResult.GetValue(this.UserNamespace),
                    ParseNanoCpus(parseResult.GetValue(this.Cpus)),
                    ParseBytes(parseResult.GetValue(this.Memory)),
                    ParseBytes(parseResult.GetValue(this.MemoryReservation)),
                    parseResult.GetValue(this.PidsLimit),
                    parseResult.GetValue(this.CpuShares),
                    parseResult.GetValue(this.CpuPeriod),
                    parseResult.GetValue(this.CpuQuota),
                    parseResult.GetValue(this.CpusetCpus),
                    dnsOptions,
                    parseResult.GetValue(this.Uts),
                    volumesFrom,
                    gpus,
                    parseResult.GetValue(this.Isolation),
                    parseResult.GetValue(this.Runtime),
                    parseResult.GetValue(this.OomKillDisable),
                    parseResult.GetValue(this.OomScoreAdj));
                ContainerHealthConfig? health = HealthConfiguration(
                    parseResult.GetValue(this.NoHealthcheck),
                    parseResult.GetValue(this.HealthCommand),
                    parseResult.GetValue(this.HealthInterval),
                    parseResult.GetValue(this.HealthTimeout),
                    parseResult.GetValue(this.HealthStartPeriod),
                    parseResult.GetValue(this.HealthStartInterval),
                    parseResult.GetValue(this.HealthRetries));
                IReadOnlyList<string> command = Values(
                    parseResult.GetValue(this.ContainerCommand));
                bool interactive = parseResult.GetValue(this.Interactive);
                bool tty = parseResult.GetValue(this.Tty);
                bool run = parseResult.CommandResult.Command.Name == "run";
                IReadOnlyList<string> attach = run
                    ? Values(parseResult.GetValue(this.Attach))
                    : [];
                bool openStandardInput = interactive;
                bool attachStandardInput = interactive;
                bool attachStandardOutput = attach.Count == 0 && (interactive || tty);
                bool attachStandardError = attach.Count == 0 && (interactive || tty);
                foreach (string stream in attach)
                {
                    switch (stream.ToLowerInvariant())
                    {
                        case "stdin":
                            attachStandardInput = true;
                            break;
                        case "stdout":
                            attachStandardOutput = true;
                            break;
                        case "stderr":
                            attachStandardError = true;
                            break;
                        case "none":
                            attachStandardInput = false;
                            attachStandardOutput = false;
                            attachStandardError = false;
                            break;
                        default:
                            throw new DockerConfigurationException(
                                "Attach must be stdout, stderr, stdin, or none.");
                    }
                }

                return new CreateContainerRequest(
                    new CreateContainerParameters
                    {
                        Image = parseResult.GetRequiredValue(this.Image),
                        Command = command.Count == 0 ? null : command,
                        Environment = environment.Count == 0
                            ? null
                            : AssignmentValues(environment, true),
                        Entrypoint = EntrypointValue(parseResult.GetValue(this.Entrypoint)),
                        WorkingDirectory = parseResult.GetValue(this.WorkingDirectory),
                        Hostname = parseResult.GetValue(this.Hostname),
                        Domainname = parseResult.GetValue(this.Domainname),
                        MacAddress = parseResult.GetValue(this.MacAddress),
                        Tty = tty
                            && (!run
                                || (!detached
                                    && (attachStandardInput
                                        || attachStandardOutput
                                        || attachStandardError)))
                            ? true
                            : null,
                        OpenStdin = openStandardInput ? true : null,
                        AttachStdin = attachStandardInput ? true : null,
                        StopSignal = parseResult.GetValue(this.StopSignal),
                        User = parseResult.GetValue(this.User),
                        Healthcheck = health,
                        AttachStandardOutput = run && attachStandardOutput
                            ? true
                            : null,
                        AttachStandardError = run && attachStandardError
                            ? true
                            : null,
                        Labels = labels.Count == 0
                            ? null
                            : AssignmentMap(labels),
                        ExposedPorts = ExposedPortValues(expose, publish) is { Count: > 0 } ports
                            ? ExposedPorts(ports)
                            : null,
                        HostConfig = hostConfig,
                        Name = parseResult.GetValue(this.Name),
                        Platform = parseResult.GetValue(this.Platform),
                    },
                    attachStandardInput,
                    attachStandardOutput,
                    attachStandardError,
                    tty);
            }

            private static IReadOnlyList<string>? EntrypointValue(string? value)
            {
                return string.IsNullOrWhiteSpace(value) ? null : [value];
            }

            private static ContainerLogConfig? CreateLogConfig(
                string? driver,
                IReadOnlyDictionary<string, string> options)
            {
                if (string.IsNullOrWhiteSpace(driver) && options.Count == 0)
                    return null;

                return new ContainerLogConfig
                {
                    Type = string.IsNullOrWhiteSpace(driver) ? null : driver,
                    Config = options.Count == 0 ? null : options,
                };
            }

            private static ContainerHostConfig? CreateHostConfig(
                IReadOnlyList<string> binds,
                IReadOnlyList<string> published,
                string? umask,
                bool privileged,
                IReadOnlyList<string> dns,
                ContainerRestartPolicy? restart,
                IReadOnlyList<string> devices,
                IReadOnlyList<string> extraHosts,
                IReadOnlyList<string> capAdd,
                IReadOnlyList<string> capDrop,
                bool readOnly,
                bool init,
                long? shmSize,
                int? stopTimeout,
                IReadOnlyDictionary<string, string> tmpfs,
                IReadOnlyList<string> ulimits,
                IReadOnlyList<string> groupAdd,
                IReadOnlyDictionary<string, string> sysctls,
                IReadOnlyList<string> securityOptions,
                IReadOnlyList<string> dnsSearch,
                ContainerLogConfig? logConfig,
                string? network,
                string? ipc,
                string? pid,
                string? userNamespace,
                long? nanoCpus,
                long? memory,
                long? memoryReservation,
                long? pidsLimit,
                long? cpuShares,
                long? cpuPeriod,
                long? cpuQuota,
                string? cpusetCpus,
                IReadOnlyList<string> dnsOptions,
                string? uts,
                IReadOnlyList<string> volumesFrom,
                IReadOnlyList<string> gpus,
                string? isolation,
                string? runtime,
                bool oomKillDisable,
                int? oomScoreAdj)
            {
                IReadOnlyDictionary<string, IReadOnlyList<ContainerPortBinding>> ports =
                    PublishedPorts(published);
                IReadOnlyList<ContainerDeviceMapping>? mappedDevices = devices.Count == 0
                    ? null
                    : Devices(devices);
                IReadOnlyList<ContainerDeviceRequest>? gpuRequests = gpus.Count == 0
                    ? null
                    : Gpus(gpus);
                ContainerHostConfig config = new()
                {
                    Binds = binds.Count == 0 ? null : binds,
                    PortBindings = ports.Count == 0 ? null : ports,
                    Umask = umask,
                    Privileged = privileged ? true : null,
                    Dns = dns.Count == 0 ? null : dns,
                    RestartPolicy = restart,
                    Devices = mappedDevices,
                    ExtraHosts = extraHosts.Count == 0 ? null : extraHosts,
                    CapAdd = capAdd.Count == 0 ? null : capAdd,
                    CapDrop = capDrop.Count == 0 ? null : capDrop,
                    ReadonlyRootfs = readOnly ? true : null,
                    Init = init ? true : null,
                    ShmSize = shmSize,
                    StopTimeout = stopTimeout,
                    Tmpfs = tmpfs.Count == 0 ? null : tmpfs,
                    Ulimits = ulimits.Count == 0 ? null : Ulimits(ulimits),
                    GroupAdd = groupAdd.Count == 0 ? null : groupAdd,
                    Sysctls = sysctls.Count == 0 ? null : sysctls,
                    SecurityOpt = securityOptions.Count == 0 ? null : securityOptions,
                    DnsSearch = dnsSearch.Count == 0 ? null : dnsSearch,
                    LogConfig = logConfig,
                    NetworkMode = network,
                    IpcMode = ipc,
                    PidMode = pid,
                    UsernsMode = userNamespace,
                    NanoCpus = nanoCpus,
                    Memory = memory,
                    MemoryReservation = memoryReservation,
                    PidsLimit = pidsLimit,
                    CpuShares = cpuShares,
                    CpuPeriod = cpuPeriod,
                    CpuQuota = cpuQuota,
                    CpusetCpus = cpusetCpus,
                    DnsOptions = dnsOptions.Count == 0 ? null : dnsOptions,
                    UTSMode = uts,
                    VolumesFrom = volumesFrom.Count == 0 ? null : volumesFrom,
                    DeviceRequests = gpuRequests,
                    Isolation = isolation,
                    Runtime = runtime,
                    OomKillDisable = oomKillDisable ? true : null,
                    OomScoreAdj = oomScoreAdj,
                };
                return HasHostConfiguration(config) ? config : null;
            }

            private static bool HasHostConfiguration(ContainerHostConfig config)
            {
                return config.Binds is not null
                    || config.PortBindings is not null
                    || !string.IsNullOrWhiteSpace(config.Umask)
                    || config.Privileged == true
                    || config.Dns is not null
                    || config.RestartPolicy is not null
                    || config.Devices is not null
                    || config.ExtraHosts is not null
                    || config.CapAdd is not null
                    || config.CapDrop is not null
                    || config.ReadonlyRootfs == true
                    || config.Init == true
                    || config.ShmSize is not null
                    || config.StopTimeout is not null
                    || config.Tmpfs is not null
                    || config.Ulimits is not null
                    || config.GroupAdd is not null
                    || config.Sysctls is not null
                    || config.SecurityOpt is not null
                    || config.DnsSearch is not null
                    || config.LogConfig is not null
                    || !string.IsNullOrWhiteSpace(config.NetworkMode)
                    || !string.IsNullOrWhiteSpace(config.IpcMode)
                    || !string.IsNullOrWhiteSpace(config.PidMode)
                    || !string.IsNullOrWhiteSpace(config.UsernsMode)
                    || config.NanoCpus is not null
                    || config.Memory is not null
                    || config.MemoryReservation is not null
                    || config.PidsLimit is not null
                    || config.CpuShares is not null
                    || config.CpuPeriod is not null
                    || config.CpuQuota is not null
                    || !string.IsNullOrWhiteSpace(config.CpusetCpus)
                    || config.DnsOptions is not null
                    || !string.IsNullOrWhiteSpace(config.UTSMode)
                    || config.VolumesFrom is not null
                    || config.DeviceRequests is not null
                    || !string.IsNullOrWhiteSpace(config.Isolation)
                    || !string.IsNullOrWhiteSpace(config.Runtime)
                    || config.OomKillDisable == true
                    || config.OomScoreAdj is not null;
            }
        }
    }
}
