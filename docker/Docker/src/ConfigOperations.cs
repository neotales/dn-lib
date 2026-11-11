using System.Globalization;

namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class ConfigOperations : IConfigOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConfigOperations"/> class.
        /// <para>
        /// the operations for the Engine's swarm config endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public ConfigOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<IList<ConfigResponse>> ListConfigsAsync(ConfigListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            var configs = await this.client.SendAsync<ConfigResponse[]>(HttpMethod.Get, "configs", parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return configs;
        }

        /// <inheritdoc/>
        public Task<ConfigResponse> InspectConfigAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<ConfigResponse>(HttpMethod.Get, $"configs/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ConfigCreateResponse> CreateConfigAsync(ConfigCreateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync<ConfigCreateResponse>(HttpMethod.Post, "configs/create", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateConfigAsync(
            string id,
            long version,
            ConfigCreateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentOutOfRangeException.ThrowIfNegative(version);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync(HttpMethod.Post, $"configs/{Uri.EscapeDataString(id)}/update", new Dictionary<string, string?> { ["version"] = version.ToString(CultureInfo.InvariantCulture) }, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveConfigAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync(HttpMethod.Delete, $"configs/{Uri.EscapeDataString(id)}", cancellationToken);
        }
    }
}
