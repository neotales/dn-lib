using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains summary information returned by <c>GET /containers/json</c>.
    /// </summary>
    public sealed class ContainerListResponse
    {
        /// <summary>
        /// Gets the container ID.
        /// </summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>
        /// Gets the container names.
        /// </summary>
        [JsonPropertyName("Names")]
        public IReadOnlyList<string> Names { get; init; } = [];

        /// <summary>
        /// Gets the container image name.
        /// </summary>
        [JsonPropertyName("Image")]
        public string Image { get; init; } = string.Empty;

        /// <summary>
        /// Gets the image ID.
        /// </summary>
        [JsonPropertyName("ImageID")]
        public string ImageId { get; init; } = string.Empty;

        /// <summary>
        /// Gets the command used to start the container.
        /// </summary>
        [JsonPropertyName("Command")]
        public string Command { get; init; } = string.Empty;

        /// <summary>
        /// Gets the Unix timestamp when the container was created.
        /// </summary>
        [JsonPropertyName("Created")]
        public long Created
        {
            get; init;
        }

        /// <summary>
        /// Gets the container state.
        /// </summary>
        [JsonPropertyName("State")]
        public string State { get; init; } = string.Empty;

        /// <summary>
        /// Gets the human-readable container status.
        /// </summary>
        [JsonPropertyName("Status")]
        public string Status { get; init; } = string.Empty;

        /// <summary>
        /// Gets the published and exposed ports.
        /// </summary>
        [JsonPropertyName("Ports")]
        public IReadOnlyList<ContainerListPort> Ports { get; init; } = [];

        /// <summary>
        /// Gets the container labels.
        /// </summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();

        /// <summary>
        /// Gets the container's writable-layer size in bytes, when the daemon reports it.
        /// </summary>
        [JsonPropertyName("SizeRw")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? SizeRw
        {
            get; init;
        }

        /// <summary>Gets mounts reported with the container summary.</summary>
        [JsonPropertyName("Mounts")]
        public IReadOnlyList<ContainerMountSummary> Mounts { get; init; } = [];
    }

    /// <summary>A mount entry on a container summary.</summary>
    public sealed class ContainerMountSummary
    {
        /// <summary>Gets the mount type, such as <c>volume</c>.</summary>
        [JsonPropertyName("Type")]
        public string Type { get; init; } = string.Empty;

        /// <summary>Gets the volume name when the mount is a volume.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;
    }

    /// <summary>
    /// Contains one port entry from <c>GET /containers/json</c>.
    /// </summary>
    public sealed class ContainerListPort
    {
        /// <summary>Gets the host address the port is bound to.</summary>
        [JsonPropertyName("IP")]
        public string Ip { get; init; } = string.Empty;

        /// <summary>Gets the port inside the container.</summary>
        [JsonPropertyName("PrivatePort")]
        public int PrivatePort
        {
            get; init;
        }

        /// <summary>Gets the port published on the host.</summary>
        [JsonPropertyName("PublicPort")]
        public int PublicPort
        {
            get; init;
        }

        /// <summary>Gets the port protocol, such as <c>tcp</c>.</summary>
        [JsonPropertyName("Type")]
        public string Type { get; init; } = string.Empty;
    }
}
