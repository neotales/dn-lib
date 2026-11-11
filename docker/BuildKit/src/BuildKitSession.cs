namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// A BuildKit control session. Disposing it or cancelling the token passed to
    /// <see cref="BuildKitClient.OpenSessionAsync(BuildKitSessionOptions, CancellationToken)"/>
    /// closes the session.
    /// </summary>
    public sealed class BuildKitSession : IAsyncDisposable
    {
        private readonly CancellationTokenSource lifetime;

        private readonly BuildKitSessionTransport transport;

        private readonly BuildKitSessionLoop loop;

        private int disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitSession"/> class.
        /// <para>
        /// the handle a caller holds while the session is open.
        /// </para>
        /// </summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <param name="lifetime">The source the session's lifetime is cancelled from.</param>
        /// <param name="transport">The transport the session's connection runs over.</param>
        /// <param name="loop">The session loop that owns this stream.</param>
        internal BuildKitSession(
            string id,
            BuildKitSessionOptions options,
            CancellationTokenSource lifetime,
            BuildKitSessionTransport transport,
            BuildKitSessionLoop loop)
        {
            this.Id = id;
            this.HasLocalFiles = options.Files is not null;
            this.CapturesExports = options.ExportCapture is not null;
            this.lifetime = lifetime;
            this.transport = transport;
            this.loop = loop;
            this.Completion = loop.Completed;
        }

        /// <summary>Gets the session id advertised to buildkitd.</summary>
        public string Id
        {
            get;
        }

        /// <summary>Gets completes when the session closes. Cancellation completes it successfully.</summary>
        public Task Completion
        {
            get;
        }

        /// <summary>Closes the session.</summary>
        /// <returns>A task that completes when the session has closed.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0)
            {
                await this.Completion.ConfigureAwait(false);
                return;
            }

            try
            {
                await this.lifetime.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
            }

            try
            {
                await this.Completion.ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
            finally
            {
                await this.transport.DisposeAsync().ConfigureAwait(false);
                this.loop.Dispose();
                this.lifetime.Dispose();
            }
        }

        /// <summary>
        /// Gets a value indicating whether the session was opened with local files to send.
        /// </summary>
        internal bool HasLocalFiles
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether the session's output is captured for the caller rather than
        /// only reported as progress.
        /// </summary>
        internal bool CapturesExports
        {
            get;
        }

        /// <summary>Gets SSH relay failures this session observed.</summary>
        internal IReadOnlyList<string> SshFailures
            => this.loop.SshFailures;

        /// <summary>
        /// Gets a value indicating whether the session is open and its input pump has started.
        /// </summary>
        internal Task Ready
            => this.loop.Ready;
    }
}
