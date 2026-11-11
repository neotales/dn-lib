using System.Text.Json;

namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class InspectOperations : IInspectOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="InspectOperations"/> class.
        /// <para>
        /// the operations for the Engine's generic inspect endpoint.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        internal InspectOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<DockerInspectResponse> InspectAsync(
            string id,
            DockerInspectObjectType objectType,
            DockerInspectParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            if (parameters?.IncludeSize == true && objectType is not DockerInspectObjectType.Container)
                throw new DockerConfigurationException("Docker inspect size information is available only for containers.");

            var path = objectType switch
            {
                DockerInspectObjectType.Container => $"containers/{Uri.EscapeDataString(id)}/json",
                DockerInspectObjectType.Image => $"images/{Uri.EscapeDataString(id)}/json",
                DockerInspectObjectType.Network => $"networks/{Uri.EscapeDataString(id)}",
                DockerInspectObjectType.Volume => $"volumes/{Uri.EscapeDataString(id)}",
                DockerInspectObjectType.Node => $"nodes/{Uri.EscapeDataString(id)}",
                DockerInspectObjectType.Service => $"services/{Uri.EscapeDataString(id)}",
                DockerInspectObjectType.Task => $"tasks/{Uri.EscapeDataString(id)}",
                DockerInspectObjectType.Plugin => $"plugins/{Uri.EscapeDataString(id)}/json",
                DockerInspectObjectType.Secret => $"secrets/{Uri.EscapeDataString(id)}",
                DockerInspectObjectType.Config => $"configs/{Uri.EscapeDataString(id)}",
                _ => throw new ArgumentOutOfRangeException(nameof(objectType)),
            };
            var value = await this.client.SendAsync<JsonElement>(HttpMethod.Get, path, parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return new DockerInspectResponse(id, objectType, value);
        }
    }
}
