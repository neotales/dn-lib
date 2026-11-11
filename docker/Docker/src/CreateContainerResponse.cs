using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains the response from creating a Docker container.
    /// </summary>
    public sealed class CreateContainerResponse
    {
        /// <summary>
        /// Gets the ID of the created container.
        /// </summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>
        /// Gets warnings reported while creating the container.
        /// </summary>
        [JsonPropertyName("Warnings")]
        public IReadOnlyList<string> Warnings { get; init; } = [];
    }
}
