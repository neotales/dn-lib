using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies a Docker container checkpoint.</summary>
    public sealed class ContainerCheckpointCreateParameters
    {
        /// <summary>Gets the checkpoint identifier.</summary>
        [JsonPropertyName("CheckpointID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets whether Docker should stop the container after checkpointing.</summary>
        [JsonPropertyName("Exit")]
        public bool? Exit
        {
            get; init;
        }
    }

    /// <summary>Describes a Docker container checkpoint.</summary>
    public sealed class ContainerCheckpointResponse
    {
        /// <summary>Gets the checkpoint name.</summary>
        public string Name { get; init; } = string.Empty;
    }
}
