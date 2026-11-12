namespace Neotales.Docker.Cli.Exec
{
    /// <summary>
    /// Copies bytes between a caller and a duplex Docker stream.
    /// </summary>
    public static class AttachedCopy
    {
        /// <summary>
        /// Copies <paramref name="input"/> into <paramref name="session"/> until
        /// output ends, and copies session output to <paramref name="output"/> or
        /// <paramref name="error"/>.
        /// </summary>
        /// <param name="session">The attached exec or attach stream.</param>
        /// <param name="input">
        /// Standard input to copy. <see langword="null"/> attaches no input.
        /// </param>
        /// <param name="output">The stream that receives standard output.</param>
        /// <param name="error">
        /// The stream that receives standard error. A TTY session writes every
        /// byte to <paramref name="output"/>.
        /// </param>
        /// <param name="cancellationToken">A token that cancels both copies.</param>
        /// <returns>A task that completes when output reaches end of stream.</returns>
        public static async Task CopyAsync(
            DockerAttachment session,
            Stream? input,
            Stream output,
            Stream error,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(error);

            using CancellationTokenSource linked = CancellationTokenSource
                .CreateLinkedTokenSource(cancellationToken);
            Task inputTask = input is null
                ? Task.CompletedTask
                : CopyInputAsync(session, input, linked.Token);
            try
            {
                await CopyOutputAsync(session, output, error, linked.Token)
                    .ConfigureAwait(false);
            }
            finally
            {
                await linked.CancelAsync().ConfigureAwait(false);
                try
                {
                    await inputTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        private static async Task CopyInputAsync(
            DockerAttachment session,
            Stream input,
            CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[4096];
            try
            {
                while (true)
                {
                    int read = await input
                        .ReadAsync(buffer, cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0)
                        return;

                    await session
                        .WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                        .ConfigureAwait(false);
                    await session.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (IOException)
            {
            }
        }

        private static async Task CopyOutputAsync(
            DockerAttachment session,
            Stream output,
            Stream error,
            CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[4096];
            while (true)
            {
                DockerStreamReadResult read = await session
                    .ReadOutputAsync(buffer, cancellationToken)
                    .ConfigureAwait(false);
                if (read.IsEndOfStream)
                    return;

                Stream target = read.Stream == ContainerLogSource.StandardError
                    ? error
                    : output;
                await target
                    .WriteAsync(buffer.AsMemory(0, read.Count), cancellationToken)
                    .ConfigureAwait(false);
                await target.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
