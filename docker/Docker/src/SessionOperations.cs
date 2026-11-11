namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class SessionOperations : ISessionOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="SessionOperations"/> class.
        /// <para>
        /// the operations for the Engine's attach and exec session endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public SessionOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task<Stream> OpenSessionAsync(CancellationToken cancellationToken = default)
        {
            return this.client.OpenSessionAsync(cancellationToken);
        }
    }
}
