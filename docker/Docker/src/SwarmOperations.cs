namespace Neotales.Docker
{

    using System.Globalization;

    /// <inheritdoc/>
    internal sealed class SwarmOperations : ISwarmOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="SwarmOperations"/> class.
        /// <para>
        /// the operations for the Engine's swarm endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public SwarmOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task<SwarmUnlockResponse> GetUnlockKeyAsync(CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<SwarmUnlockResponse>(HttpMethod.Get, "swarm/unlockkey", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<string> InitializeAsync(SwarmInitializeParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.ListenAddress);
            return this.client.SendAsync<string>(HttpMethod.Post, "swarm/init", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<SwarmInspectResponse> InspectAsync(CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<SwarmInspectResponse>(HttpMethod.Get, "swarm", cancellationToken);
        }

        /// <inheritdoc/>
        public Task JoinAsync(SwarmJoinParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.JoinToken);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.RemoteAddress);
            return this.client.SendAsync(HttpMethod.Post, "swarm/join", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task LeaveAsync(SwarmLeaveParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync(
                HttpMethod.Post,
                "swarm/leave",
                new Dictionary<string, string?>
                {
                    ["force"] = parameters?.Force?.ToString().ToLowerInvariant(),
                },
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task UnlockAsync(SwarmUnlockParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.UnlockKey);
            return this.client.SendAsync(HttpMethod.Post, "swarm/unlock", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateAsync(long version, SwarmUpdateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(version);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync(HttpMethod.Post, "swarm/update", VersionQuery(version), parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<SwarmServiceCreateResponse> CreateServiceAsync(SwarmServiceCreateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync<SwarmServiceCreateResponse>(HttpMethod.Post, "services/create", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<SwarmServiceResponse> InspectServiceAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<SwarmServiceResponse>(HttpMethod.Get, $"services/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<SwarmServiceResponse>> ListServicesAsync(SwarmServiceListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            var services = await this.client.SendAsync<SwarmServiceResponse[]>(HttpMethod.Get, "services", parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return services;
        }

        /// <inheritdoc/>
        public Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
            string id,
            long version,
            SwarmServiceCreateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentOutOfRangeException.ThrowIfNegative(version);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync<SwarmServiceUpdateResponse>(HttpMethod.Post, $"services/{Uri.EscapeDataString(id)}/update", VersionQuery(version), parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<SwarmServiceUpdateResponse> RollbackServiceAsync(
            string id,
            long version,
            SwarmServiceCreateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentOutOfRangeException.ThrowIfNegative(version);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync<SwarmServiceUpdateResponse>(
                HttpMethod.Post,
                $"services/{Uri.EscapeDataString(id)}/update",
                RollbackQuery(version),
                parameters,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync(HttpMethod.Delete, $"services/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendMultiplexedStreamAsync(HttpMethod.Get, $"services/{Uri.EscapeDataString(id)}/logs", parameters.ToQuery(), null, cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<SwarmNodeResponse>> ListNodesAsync(CancellationToken cancellationToken = default)
        {
            var nodes = await this.client.SendAsync<SwarmNodeResponse[]>(HttpMethod.Get, "nodes", cancellationToken).ConfigureAwait(false);
            return nodes;
        }

        /// <inheritdoc/>
        public Task<SwarmNodeResponse> InspectNodeAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<SwarmNodeResponse>(HttpMethod.Get, $"nodes/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateNodeAsync(
            string id,
            long version,
            SwarmNodeUpdateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentOutOfRangeException.ThrowIfNegative(version);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync(HttpMethod.Post, $"nodes/{Uri.EscapeDataString(id)}/update", VersionQuery(version), parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveNodeAsync(string id, bool? force = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync(HttpMethod.Delete, $"nodes/{Uri.EscapeDataString(id)}", new Dictionary<string, string?> { ["force"] = force?.ToString().ToLowerInvariant() }, cancellationToken);
        }

        private static Dictionary<string, string?> VersionQuery(long version)
        {
            return new Dictionary<string, string?> { ["version"] = version.ToString(CultureInfo.InvariantCulture) };
        }

        private static Dictionary<string, string?> RollbackQuery(long version)
        {
            return new Dictionary<string, string?>
            {
                ["version"] = version.ToString(CultureInfo.InvariantCulture),
                ["rollback"] = "previous",
            };
        }
    }
}
