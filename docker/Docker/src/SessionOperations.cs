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

        /// <inheritdoc/>
        public Task<Stream> OpenBuildKitAsync(CancellationToken cancellationToken = default)
            => this.client.OpenSessionAsync(cancellationToken, "/grpc");

        /// <inheritdoc/>
        public Task<Stream> OpenBuildKitSessionAsync(string id, IReadOnlyList<string> methods, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(methods);
            var headers = new System.Text.StringBuilder();
            Append("X-Docker-Expose-Session-Uuid", id);
            Append("X-Docker-Expose-Session-Sharedkey", Guid.NewGuid().ToString("N"));
            foreach (var method in methods)
                Append("X-Docker-Expose-Session-Grpc-Method", method);
            return this.client.OpenSessionAsync(cancellationToken, "/session", headers.ToString());

            void Append(string name, string value)
            {
                if (value.Contains('\r') || value.Contains('\n'))
                    throw new ArgumentException("Session metadata cannot contain line breaks.");
                headers.Append(name).Append(": ").Append(value).Append("\r\n");
            }
        }
    }
}
