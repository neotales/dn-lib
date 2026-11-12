using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies Docker Swarm task filters.</summary>
    public sealed class TaskListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders TaskListParameters as the query string the Engine expects, omitting anything the
        /// caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }

    /// <summary>Contains a Docker Swarm task.</summary>
    public sealed class TaskResponse
    {
        /// <summary>Gets the task ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the service ID that owns the task.</summary>
        [JsonPropertyName("ServiceID")]
        public string ServiceId { get; init; } = string.Empty;

        /// <summary>Gets the node assigned to run the task.</summary>
        [JsonPropertyName("NodeID")]
        public string NodeId { get; init; } = string.Empty;

        /// <summary>Gets the task slot.</summary>
        [JsonPropertyName("Slot")]
        public long Slot
        {
            get; init;
        }

        /// <summary>Gets the state the orchestrator wants.</summary>
        [JsonPropertyName("DesiredState")]
        public string DesiredState { get; init; } = string.Empty;

        /// <summary>Gets task status.</summary>
        [JsonPropertyName("Status")]
        public DockerTaskStatus? Status
        {
            get; init;
        }

        /// <summary>Gets the task specification, including the container image.</summary>
        [JsonPropertyName("Spec")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public JsonElement? Specification
        {
            get; init;
        }
    }

    /// <summary>Contains Docker Swarm task status.</summary>
    public sealed class DockerTaskStatus
    {
        /// <summary>Gets the desired or current state.</summary>
        [JsonPropertyName("State")]
        public string State { get; init; } = string.Empty;

        /// <summary>Gets a status message.</summary>
        [JsonPropertyName("Message")]
        public string? Message
        {
            get; init;
        }

        /// <summary>Gets the daemon error reported for a failed task.</summary>
        [JsonPropertyName("Err")]
        public string? Error
        {
            get; init;
        }

        /// <summary>Gets when the daemon recorded this status.</summary>
        [JsonPropertyName("Timestamp")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTimeOffset? Timestamp
        {
            get; init;
        }
    }

    /// <summary>Contains image distribution metadata returned by the Docker Engine.</summary>
    public sealed class DistributionInspectResponse
    {
        /// <summary>Gets the image descriptor.</summary>
        [JsonPropertyName("Descriptor")]
        public DockerImageDescriptor? Descriptor
        {
            get; init;
        }

        /// <summary>Gets the available image platforms.</summary>
        [JsonPropertyName("Platforms")]
        public IReadOnlyList<JsonElement> Platforms { get; init; } = [];
    }

    /// <summary>Contains an OCI image descriptor.</summary>
    public sealed class DockerImageDescriptor
    {
        /// <summary>Gets OCI descriptor annotations, including in-toto predicate type metadata.</summary>
        [JsonPropertyName("annotations")]
        public IReadOnlyDictionary<string, string>? Annotations
        {
            get; init;
        }

        /// <summary>Gets the descriptor media type.</summary>
        [JsonPropertyName("mediaType")]
        public string MediaType { get; init; } = string.Empty;

        /// <summary>Gets the content digest.</summary>
        [JsonPropertyName("digest")]
        public string Digest { get; init; } = string.Empty;

        /// <summary>Gets the content size in bytes.</summary>
        [JsonPropertyName("size")]
        public long Size
        {
            get; init;
        }
    }
}
