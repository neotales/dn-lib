using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains Docker Engine version information returned by <c>GET /version</c>.
    /// </summary>
    public sealed class DockerVersionResponse
    {
        /// <summary>
        /// Gets the Docker Engine version.
        /// </summary>
        [JsonPropertyName("Version")]
        public string Version { get; init; } = string.Empty;

        /// <summary>
        /// Gets the highest API version supported by the Docker Engine.
        /// </summary>
        [JsonPropertyName("ApiVersion")]
        public string ApiVersion { get; init; } = string.Empty;

        /// <summary>
        /// Gets the minimum API version supported by the Docker Engine.
        /// </summary>
        [JsonPropertyName("MinAPIVersion")]
        public string? MinimumApiVersion
        {
            get; init;
        }

        /// <summary>
        /// Gets the operating system on which the Docker Engine runs.
        /// </summary>
        [JsonPropertyName("Os")]
        public string OperatingSystem { get; init; } = string.Empty;

        /// <summary>
        /// Gets the Docker Engine architecture.
        /// </summary>
        [JsonPropertyName("Arch")]
        public string Architecture { get; init; } = string.Empty;

        /// <summary>Gets the Engine git commit.</summary>
        [JsonPropertyName("GitCommit")]
        public string GitCommit { get; init; } = string.Empty;

        /// <summary>Gets the Go version used to build the Engine.</summary>
        [JsonPropertyName("GoVersion")]
        public string GoVersion { get; init; } = string.Empty;

        /// <summary>Gets the kernel version reported by the Engine.</summary>
        [JsonPropertyName("KernelVersion")]
        public string KernelVersion { get; init; } = string.Empty;

        /// <summary>Gets when the Engine binary was built.</summary>
        [JsonPropertyName("BuildTime")]
        public string BuildTime { get; init; } = string.Empty;

        /// <summary>Gets Engine components such as containerd and runc.</summary>
        [JsonPropertyName("Components")]
        public IReadOnlyList<DockerVersionComponent> Components { get; init; } = [];
    }

    /// <summary>One component from <c>GET /version</c>.</summary>
    public sealed class DockerVersionComponent
    {
        /// <summary>Gets the component name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the component version.</summary>
        [JsonPropertyName("Version")]
        public string Version { get; init; } = string.Empty;

        /// <summary>Gets component details such as git commit and build time.</summary>
        [JsonPropertyName("Details")]
        public JsonElement Details
        {
            get; init;
        }
    }
}
