namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class SystemOperations : ISystemOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="SystemOperations"/> class.
        /// <para>
        /// the operations for the Engine's daemon level endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public SystemOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task PingAsync(CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync(HttpMethod.Get, "_ping", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<DockerVersionResponse> GetVersionAsync(CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<DockerVersionResponse>(HttpMethod.Get, "version", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<DockerSystemInfoResponse> GetSystemInfoAsync(CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<DockerSystemInfoResponse>(HttpMethod.Get, "info", cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<DockerEventResponse> GetEventsAsync(DockerEventsParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendStreamAsync<DockerEventResponse>(HttpMethod.Get, "events", parameters?.ToQuery(), null, null, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<DockerDiskUsageResponse> GetDiskUsageAsync(CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<DockerDiskUsageResponse>(HttpMethod.Get, "system/df", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<RegistryAuthenticationResponse> AuthenticateRegistryAsync(RegistryAuthentication authentication, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(authentication);
            return this.client.SendAsync<RegistryAuthenticationResponse>(HttpMethod.Post, "auth", null, authentication, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<BuilderPruneResponse> PruneBuildCacheAsync(BuilderPruneParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<BuilderPruneResponse>(HttpMethod.Post, "build/prune", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<SystemPruneResponse> PruneSystemAsync(SystemPruneParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<SystemPruneResponse>(HttpMethod.Post, "system/prune", parameters?.ToQuery(), cancellationToken);
        }
    }
}
