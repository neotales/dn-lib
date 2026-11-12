namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class ContainerOperations : IContainerOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="ContainerOperations"/> class.
        /// <para>
        /// the operations for the Engine's container endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public ContainerOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task<CreateContainerResponse> CreateContainerAsync(CreateContainerParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Image);

            // Resolve the convenience MAC before I/O so ambiguous/shared-network
            // requests fail locally, not midway through writing an HTTP body.
            _ = parameters.NetworkingConfiguration;
            return this.client.SendAsync<CreateContainerResponse>(HttpMethod.Post, "containers/create", parameters.ToQuery(), parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ContainerInspectResponse> InspectContainerAsync(
            string id,
            ContainerInspectParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendAsync<ContainerInspectResponse>(
                HttpMethod.Get,
                $"containers/{Uri.EscapeDataString(id)}/json",
                parameters?.ToQuery(),
                cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> GetLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);

            return this.client.SendMultiplexedStreamAsync(
                HttpMethod.Get,
                $"containers/{Uri.EscapeDataString(id)}/logs",
                parameters.ToQuery(),
                null,
                cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<DockerAttachment> AttachContainerAsync(string id, ContainerAttachParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);

            if (parameters.Transport == ContainerAttachTransport.WebSocket)
            {
                return await this.client.OpenWebSocketStreamAsync(
                    $"containers/{Uri.EscapeDataString(id)}/attach/ws",
                    parameters.ToQuery(),
                    multiplexed: false,
                    cancellationToken).ConfigureAwait(false);
            }

            var inspection = await this.InspectContainerAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
            return await this.client.OpenHijackedStreamAsync(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(id)}/attach",
                parameters.ToQuery(),
                null,
                multiplexed: !inspection.Config.Tty,
                cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<ContainerArchiveResponse> GetArchiveAsync(
            string id,
            ContainerArchiveParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Path);
            return this.client.GetArchiveAsync(HttpMethod.Get, $"containers/{Uri.EscapeDataString(id)}/archive", parameters.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<Stream> ExportContainerAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.GetResponseStreamAsync($"containers/{Uri.EscapeDataString(id)}/export", cancellationToken);
        }

        /// <inheritdoc/>
        public Task CreateCheckpointAsync(
            string id,
            ContainerCheckpointCreateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Id);
            return this.client.SendAsync(HttpMethod.Post, $"containers/{Uri.EscapeDataString(id)}/checkpoints", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<ContainerCheckpointResponse>> ListCheckpointsAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return await this.client.SendAsync<ContainerCheckpointResponse[]>(HttpMethod.Get, $"containers/{Uri.EscapeDataString(id)}/checkpoints", cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task RemoveCheckpointAsync(string id, string checkpointId, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentException.ThrowIfNullOrWhiteSpace(checkpointId);
            return this.client.SendAsync(HttpMethod.Delete, $"containers/{Uri.EscapeDataString(id)}/checkpoints/{Uri.EscapeDataString(checkpointId)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ContainerPathStatResponse> InspectArchiveAsync(
            string id,
            ContainerArchiveParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Path);
            return this.client.GetArchiveStatAsync($"containers/{Uri.EscapeDataString(id)}/archive", parameters.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task ExtractArchiveAsync(
            string id,
            ContainerArchiveExtractParameters parameters,
            Stream archive,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Path);
            ArgumentNullException.ThrowIfNull(archive);
            return this.client.SendAsync(HttpMethod.Put, $"containers/{Uri.EscapeDataString(id)}/archive", parameters.ToQuery(), new DockerStreamContent(archive, "application/x-tar"), cancellationToken);
        }

        /// <inheritdoc/>
        public Task KillContainerAsync(
            string id,
            ContainerKillParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendAsync(HttpMethod.Post, $"containers/{Uri.EscapeDataString(id)}/kill", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<bool> PauseContainerAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendForStateChangeAsync(HttpMethod.Post, $"containers/{Uri.EscapeDataString(id)}/pause", null, cancellationToken);
        }

        /// <inheritdoc/>
        public Task RenameContainerAsync(string id, string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            return this.client.SendAsync(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(id)}/rename",
                new Dictionary<string, string?> { ["name"] = name },
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<bool> RestartContainerAsync(
            string id,
            ContainerRestartParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendForStateChangeAsync(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(id)}/restart",
                parameters?.ToQuery(),
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<bool> UnpauseContainerAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendForStateChangeAsync(HttpMethod.Post, $"containers/{Uri.EscapeDataString(id)}/unpause", null, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ContainerWaitResponse> WaitContainerAsync(
            string id,
            ContainerWaitParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendAsync<ContainerWaitResponse>(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(id)}/wait",
                parameters?.ToQuery(),
                cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerStatsResponse> GetStatsAsync(
            string id,
            ContainerStatsParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendStreamAsync<ContainerStatsResponse>(
                HttpMethod.Get,
                $"containers/{Uri.EscapeDataString(id)}/stats",
                parameters?.ToQuery(),
                null,
                null,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ContainerProcessesResponse> ListProcessesAsync(
            string id,
            ContainerProcessesParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<ContainerProcessesResponse>(HttpMethod.Get, $"containers/{Uri.EscapeDataString(id)}/top", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<ContainerFileSystemChangeResponse>> GetChangesAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            var changes = await this.client.SendAsync<ContainerFileSystemChangeResponse[]>(HttpMethod.Get, $"containers/{Uri.EscapeDataString(id)}/changes", cancellationToken).ConfigureAwait(false);
            return changes;
        }

        /// <inheritdoc/>
        public Task<ContainerUpdateResponse> UpdateContainerAsync(string id, ContainerUpdateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync<ContainerUpdateResponse>(HttpMethod.Post, $"containers/{Uri.EscapeDataString(id)}/update", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task ResizeTtyAsync(string id, ContainerResizeParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync(HttpMethod.Post, $"containers/{Uri.EscapeDataString(id)}/resize", parameters.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ContainerPruneResponse> PruneContainersAsync(ContainerPruneParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<ContainerPruneResponse>(HttpMethod.Post, "containers/prune", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveContainerAsync(string id, ContainerRemoveParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);

            return this.client.SendAsync(HttpMethod.Delete, $"containers/{Uri.EscapeDataString(id)}", parameters.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<bool> StartContainerAsync(
            string id,
            ContainerStartParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendForStateChangeAsync(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(id)}/start",
                parameters?.ToQuery(),
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<bool> StopContainerAsync(string id, ContainerStopParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);

            return this.client.SendForStateChangeAsync(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(id)}/stop",
                parameters.ToQuery(),
                cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<ContainerListResponse>> ListContainersAsync(ContainersListParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);

            var containers = await this.client.SendAsync<ContainerListResponse[]>(HttpMethod.Get, "containers/json", parameters.ToQuery(), cancellationToken).ConfigureAwait(false);
            return containers;
        }

        /// <summary>
        /// Inspects a container, returning null when the Engine does not have it.
        /// </summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal Task<ContainerInspectResponse?> TryInspectContainerAsync(
            string id,
            ContainerInspectParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendOptionalAsync<ContainerInspectResponse>(
                HttpMethod.Get,
                $"containers/{Uri.EscapeDataString(id)}/json",
                parameters?.ToQuery(),
                cancellationToken);
        }

        /// <summary>
        /// Streams the daemon's statistics for one container.
        /// </summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal IAsyncEnumerable<ContainerStatsSample> GetStatsSamplesAsync(
            string id,
            ContainerStatsParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendStreamAsync<ContainerStatsSample>(
                HttpMethod.Get,
                $"containers/{Uri.EscapeDataString(id)}/stats",
                parameters?.ToQuery(),
                null,
                null,
                cancellationToken);
        }
    }
}
