using System.Globalization;

namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class SecretOperations : ISecretOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="SecretOperations"/> class.
        /// <para>
        /// the operations for the Engine's swarm secret endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public SecretOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<IList<SecretResponse>> ListSecretsAsync(SecretListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            var secrets = await this.client.SendAsync<SecretResponse[]>(HttpMethod.Get, "secrets", parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return secrets;
        }

        /// <inheritdoc/>
        public Task<SecretResponse> InspectSecretAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<SecretResponse>(HttpMethod.Get, $"secrets/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public Task<SecretCreateResponse> CreateSecretAsync(SecretCreateParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync<SecretCreateResponse>(HttpMethod.Post, "secrets/create", null, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task UpdateSecretAsync(
            string id,
            long version,
            SecretCreateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentOutOfRangeException.ThrowIfNegative(version);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Name);
            return this.client.SendAsync(HttpMethod.Post, $"secrets/{Uri.EscapeDataString(id)}/update", new Dictionary<string, string?> { ["version"] = version.ToString(CultureInfo.InvariantCulture) }, parameters, cancellationToken);
        }

        /// <inheritdoc/>
        public Task RemoveSecretAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync(HttpMethod.Delete, $"secrets/{Uri.EscapeDataString(id)}", cancellationToken);
        }
    }
}
