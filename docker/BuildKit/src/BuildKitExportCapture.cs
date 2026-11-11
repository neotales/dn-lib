namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Bytes a BuildKit session receives from a docker, oci, or tar exporter.
    /// Pass a docker archive to <c>IImageOperations.LoadImageAsync</c>. This type
    /// does not call the Engine API.
    /// </summary>
    public sealed class BuildKitExportCapture
    {
        private readonly Dictionary<int, TaskCompletionSource<byte[]>> completions = [];

        private readonly Dictionary<int, byte[]> archives = [];

        private readonly Lock gate = new();

        /// <summary>Gets a copy of the archive written for one exporter index.</summary>
        /// <param name="exporterIndex">The solve exporter index. The first exporter is 0.</param>
        /// <returns>A new byte array holding the captured archive.</returns>
        /// <exception cref="BuildKitException">The exporter has not finished writing.</exception>
        public byte[] GetArchive(int exporterIndex = 0)
        {
            lock (this.gate)
            {
                if (!this.archives.TryGetValue(exporterIndex, out var archive))
                {
                    throw new BuildKitException(
                        $"BuildKit exporter {exporterIndex} did not return an archive.");
                }

                return [.. archive];
            }
        }

        /// <summary>
        /// Waits for one exporter to finish writing. The solve response can arrive
        /// before the last bytes of the archive reach the session, so callers must
        /// wait before reading the archive or closing the session.
        /// </summary>
        /// <param name="exporterIndex">The solve exporter index. The first exporter is 0.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>A new byte array holding the captured archive.</returns>
        public async Task<byte[]> WaitForArchiveAsync(
            int exporterIndex = 0,
            CancellationToken cancellationToken = default)
        {
            TaskCompletionSource<byte[]> completion;
            lock (this.gate)
            {
                if (this.archives.TryGetValue(exporterIndex, out var ready))
                    return [.. ready];

                if (!this.completions.TryGetValue(exporterIndex, out var found))
                {
                    found = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                    this.completions[exporterIndex] = found;
                }

                completion = found;
            }

            var captured = await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return [.. captured];
        }

        /// <summary>
        /// Records the archive one exporter finished writing, and releases whatever was waiting on
        /// it.
        /// </summary>
        /// <param name="exporterIndex">The solve's exporter index, counting from zero.</param>
        /// <param name="archive">The archive bytes to send.</param>
        internal void Complete(int exporterIndex, byte[] archive)
        {
            ArgumentNullException.ThrowIfNull(archive);
            var copy = archive.ToArray();
            TaskCompletionSource<byte[]>? completion = null;
            lock (this.gate)
            {
                this.archives[exporterIndex] = copy;
                if (this.completions.TryGetValue(exporterIndex, out var found))
                    completion = found;
            }

            completion?.TrySetResult(copy);
        }
    }
}
