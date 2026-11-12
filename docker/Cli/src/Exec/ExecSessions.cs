using Neotales.Docker.Cli.Console;

namespace Neotales.Docker.Cli.Exec
{
    /// <summary>
    /// Starts a container exec and copies the local terminal when requested.
    /// </summary>
    public static class ExecSessions
    {
        /// <summary>
        /// Creates an exec instance and returns its exit code.
        /// </summary>
        /// <param name="client">The Engine client.</param>
        /// <param name="container">The container name or ID.</param>
        /// <param name="command">The command and arguments.</param>
        /// <param name="interactive">
        /// <see langword="true"/> to attach standard input.
        /// </param>
        /// <param name="tty">
        /// <see langword="true"/> to allocate a remote TTY. Combined with
        /// <paramref name="interactive"/>, a Linux terminal is put in raw mode.
        /// </param>
        /// <param name="user">The user to run as, or <see langword="null"/>.</param>
        /// <param name="workingDirectory">
        /// The working directory, or <see langword="null"/>.
        /// </param>
        /// <param name="cancellationToken">A token that cancels the exec.</param>
        /// <returns>The exec exit code, from 0 through 255.</returns>
        public static async Task<int> RunAsync(
            DockerClient client,
            string container,
            IReadOnlyList<string> command,
            bool interactive,
            bool tty,
            string? user,
            string? workingDirectory,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentException.ThrowIfNullOrWhiteSpace(container);
            ArgumentNullException.ThrowIfNull(command);
            if (command.Count == 0)
                throw new DockerConfigurationException("An exec command is required.");

            ExecCreateResponse created = await client.Exec.CreateExecAsync(
                container,
                new ExecCreateParameters
                {
                    Command = command,
                    AttachStandardInput = interactive,
                    AttachStandardOutput = true,
                    AttachStandardError = true,
                    Tty = tty,
                    User = user,
                    WorkingDirectory = workingDirectory,
                },
                cancellationToken).ConfigureAwait(false);

            if (!interactive)
            {
                await WriteFramesAsync(client, created.Id, tty, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await CopyInteractiveAsync(client, created.Id, tty, cancellationToken)
                    .ConfigureAwait(false);
            }

            return await ExitCodeAsync(client, created.Id, cancellationToken)
                .ConfigureAwait(false);
        }

        private static async Task WriteFramesAsync(
            DockerClient client,
            string execId,
            bool tty,
            CancellationToken cancellationToken)
        {
            Stream output = System.Console.OpenStandardOutput();
            Stream error = System.Console.OpenStandardError();
            await foreach (ContainerLogFrame frame in client.Exec.StartExecAsync(
                execId,
                new ExecStartParameters { Tty = tty },
                cancellationToken).ConfigureAwait(false))
            {
                Stream target = frame.Stream == ContainerLogSource.StandardError
                    ? error
                    : output;
                await target.WriteAsync(frame.Payload, cancellationToken)
                    .ConfigureAwait(false);
                await target.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private static async Task CopyInteractiveAsync(
            DockerClient client,
            string execId,
            bool tty,
            CancellationToken cancellationToken)
        {
            await using DockerAttachment session = await client.Exec
                .StartExecInteractiveAsync(
                    execId,
                    new ExecStartParameters { Tty = tty },
                    cancellationToken)
                .ConfigureAwait(false);
            using TerminalRawMode? raw = tty
                ? TerminalRawMode.TryEnableStandardInput()
                : null;
            using CancellationTokenSource linked = CancellationTokenSource
                .CreateLinkedTokenSource(cancellationToken);
            Task resize = tty
                ? WatchSizeAsync(client, execId, linked.Token)
                : Task.CompletedTask;
            try
            {
                await AttachedCopy.CopyAsync(
                    session,
                    System.Console.OpenStandardInput(),
                    System.Console.OpenStandardOutput(),
                    System.Console.OpenStandardError(),
                    linked.Token).ConfigureAwait(false);
            }
            finally
            {
                await linked.CancelAsync().ConfigureAwait(false);
                try
                {
                    await resize.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        private static async Task WatchSizeAsync(
            DockerClient client,
            string execId,
            CancellationToken cancellationToken)
        {
            int height = -1;
            int width = -1;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (TryWindow(out int nextHeight, out int nextWidth)
                    && (nextHeight != height || nextWidth != width))
                {
                    height = nextHeight;
                    width = nextWidth;
                    try
                    {
                        await client.Exec.ResizeExecTtyAsync(
                            execId,
                            new ContainerResizeParameters
                            {
                                Height = (uint)height,
                                Width = (uint)width,
                            },
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (DockerApiException)
                    {
                    }
                }

                try
                {
                    await Task.Delay(200, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private static bool TryWindow(out int height, out int width)
        {
            height = 0;
            width = 0;
            try
            {
                if (System.Console.IsOutputRedirected)
                    return false;

                height = System.Console.WindowHeight;
                width = System.Console.WindowWidth;
                return height > 0 && width > 0;
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static async Task<int> ExitCodeAsync(
            DockerClient client,
            string execId,
            CancellationToken cancellationToken)
        {
            ExecInspectResponse inspected = await client.Exec
                .InspectExecAsync(execId, cancellationToken)
                .ConfigureAwait(false);
            for (int attempt = 0; inspected.Running && attempt < 10; attempt++)
            {
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
                inspected = await client.Exec
                    .InspectExecAsync(execId, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (inspected.ExitCode < 0 || inspected.ExitCode > 255)
                return 1;

            return (int)inspected.ExitCode;
        }
    }
}
