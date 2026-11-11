namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class NetworkOperations : INetworkOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="NetworkOperations"/> class.
        /// <para>
        /// the operations for the Engine's network endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public NetworkOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<IList<NetworkResponse>> ListNetworksAsync(NetworkListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            var networks = await this.client.SendAsync<NetworkResponse[]>(HttpMethod.Get, "networks", parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return networks;
        }

        /// <inheritdoc/>
        public Task<NetworkResponse> InspectNetworkAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<NetworkResponse>(HttpMethod.Get, $"networks/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<NetworkCreateResponse> CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync<NetworkCreateResponse>(HttpMethod.Post, "networks/create", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveNetworkAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync(HttpMethod.Delete, $"networks/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task ConnectNetworkAsync(string id, NetworkConnectParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Container);
            return this.client.SendAsync(HttpMethod.Post, $"networks/{Uri.EscapeDataString(id)}/connect", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task DisconnectNetworkAsync(
            string id,
            NetworkDisconnectParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Container);
            return this.client.SendAsync(HttpMethod.Post, $"networks/{Uri.EscapeDataString(id)}/disconnect", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<NetworkPruneResponse> PruneNetworksAsync(NetworkPruneParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<NetworkPruneResponse>(HttpMethod.Post, "networks/prune", parameters?.ToQuery(), cancellationToken);
        }
    }
}
