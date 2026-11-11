namespace Neotales.Docker
{

    /// <summary>Forwards asynchronous Docker progress records to caller-owned progress sinks without buffering.</summary>
    public static class DockerProgressReporter
    {
        /// <summary>Consumes an asynchronous progress stream and reports each record in source order.</summary>
        /// <typeparam name="T">The progress record type reported to the caller's progress sink.</typeparam>
        /// <param name="updates">The status stream to read.</param>
        /// <param name="progress">Receives every status the stream reports, on the caller's
        ///     synchronization context.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        public static async Task ReportAsync<T>(
            IAsyncEnumerable<T> updates,
            IProgress<T> progress,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(updates);
            ArgumentNullException.ThrowIfNull(progress);
            await foreach (var update in updates.WithCancellation(cancellationToken).ConfigureAwait(false))
                progress.Report(update);
        }
    }
}
