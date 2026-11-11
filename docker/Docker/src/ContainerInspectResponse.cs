using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains detailed information returned by <c>GET /containers/{id}/json</c>.
    /// </summary>
    public sealed class ContainerInspectResponse
    {
        /// <summary>
        /// Gets the container ID.
        /// </summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>
        /// Gets when the container was created.
        /// </summary>
        [JsonPropertyName("Created")]
        public DateTimeOffset Created
        {
            get; init;
        }

        /// <summary>
        /// Gets the container name.
        /// </summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the command path.
        /// </summary>
        [JsonPropertyName("Path")]
        public string Path { get; init; } = string.Empty;

        /// <summary>
        /// Gets the command arguments.
        /// </summary>
        [JsonPropertyName("Args")]
        public IReadOnlyList<string> Arguments { get; init; } = [];

        /// <summary>
        /// Gets the image ID.
        /// </summary>
        [JsonPropertyName("Image")]
        public string Image { get; init; } = string.Empty;

        /// <summary>
        /// Gets the number of times the container has restarted.
        /// </summary>
        [JsonPropertyName("RestartCount")]
        public long RestartCount
        {
            get; init;
        }

        /// <summary>
        /// Gets the writable-layer size in bytes when requested.
        /// </summary>
        [JsonPropertyName("SizeRw")]
        public long? SizeRw
        {
            get; init;
        }

        /// <summary>
        /// Gets the root filesystem size in bytes when requested.
        /// </summary>
        [JsonPropertyName("SizeRootFs")]
        public long? SizeRootFileSystem
        {
            get; init;
        }

        /// <summary>
        /// Gets the current container state.
        /// </summary>
        [JsonPropertyName("State")]
        public ContainerStateResponse? State
        {
            get; init;
        }

        /// <summary>Gets the container configuration relevant to attached streams.</summary>
        [JsonPropertyName("Config")]
        public ContainerConfigurationResponse Config { get; init; } = new();

        /// <summary>Gets the runtime network settings, including published host ports.</summary>
        [JsonPropertyName("NetworkSettings")]
        public ContainerNetworkSettingsResponse NetworkSettings { get; init; } = new();
    }

    /// <summary>Contains container configuration returned by inspection.</summary>
    public sealed class ContainerConfigurationResponse
    {
        /// <summary>Gets a value indicating whether the container was created with a TTY.</summary>
        [JsonPropertyName("Tty")]
        public bool Tty
        {
            get; init;
        }
    }

    /// <summary>Contains runtime container networking information returned by inspection.</summary>
    public sealed class ContainerNetworkSettingsResponse
    {
        /// <summary>Gets published bindings keyed by container port and protocol, for example <c>80/tcp</c>.</summary>
        [JsonPropertyName("Ports")]
        public IReadOnlyDictionary<string, IReadOnlyList<ContainerPortBinding>?> Ports { get; init; } = new Dictionary<string, IReadOnlyList<ContainerPortBinding>?>();
    }

    /// <summary>
    /// Contains a container's runtime state.
    /// </summary>
    public sealed class ContainerStateResponse
    {
        /// <summary>Gets health-check status when the container defines a health check.</summary>
        [JsonPropertyName("Health")]
        public ContainerHealthResponse? Health
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the container is running.
        /// </summary>
        [JsonPropertyName("Running")]
        public bool Running
        {
            get; init;
        }

        /// <summary>
        /// Gets the container status.
        /// </summary>
        [JsonPropertyName("Status")]
        public string Status { get; init; } = string.Empty;

        /// <summary>
        /// Gets the process exit code.
        /// </summary>
        [JsonPropertyName("ExitCode")]
        public long ExitCode
        {
            get; init;
        }

        /// <summary>
        /// Gets the process ID on the Docker host.
        /// </summary>
        [JsonPropertyName("Pid")]
        public long ProcessId
        {
            get; init;
        }

        /// <summary>
        /// Gets an error reported by the Docker Engine while starting the container.
        /// </summary>
        [JsonPropertyName("Error")]
        public string Error { get; init; } = string.Empty;
    }

    /// <summary>Contains Docker health-check state reported by container inspection.</summary>
    public sealed class ContainerHealthResponse
    {
        /// <summary>
        /// Gets the health state the Engine last observed, such as healthy or unhealthy.
        /// </summary>
        [JsonPropertyName("Status")]
        public string Status { get; init; } = string.Empty;
    }
}
