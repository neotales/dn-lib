namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class DistributionOperations : IDistributionOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="DistributionOperations"/> class.
        /// <para>
        /// the operations for the Engine's distribution endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public DistributionOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task<DistributionInspectResponse> InspectImageAsync(string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return this.client.SendAsync<DistributionInspectResponse>(HttpMethod.Get, $"distribution/{Uri.EscapeDataString(name)}/json", cancellationToken);
        }
    }
}
