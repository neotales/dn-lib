namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class VolumeOperations : IVolumeOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="VolumeOperations"/> class.
        /// <para>
        /// the operations for the Engine's volume endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public VolumeOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task<VolumeListResponse> ListVolumesAsync(VolumeListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<VolumeListResponse>(HttpMethod.Get, "volumes", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<VolumeResponse> CreateVolumeAsync(VolumeCreateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync<VolumeResponse>(HttpMethod.Post, "volumes/create", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<VolumeResponse> InspectVolumeAsync(string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync<VolumeResponse>(HttpMethod.Get, $"volumes/{Uri.EscapeDataString(name)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveVolumeAsync(string name, bool? force = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync(HttpMethod.Delete, $"volumes/{Uri.EscapeDataString(name)}", new Dictionary<string, string?> { ["force"] = force?.ToString().ToLowerInvariant() }, cancellationToken);
        }

        /// <inheritdoc/>
        public Task<VolumePruneResponse> PruneVolumesAsync(VolumePruneParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<VolumePruneResponse>(HttpMethod.Post, "volumes/prune", parameters?.ToQuery(), cancellationToken);
        }
    }
}
