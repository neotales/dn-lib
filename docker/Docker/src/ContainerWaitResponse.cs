using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains the result of waiting for a container.</summary>
    public sealed class ContainerWaitResponse
    {
        /// <summary>Gets the container exit status.</summary>
        [JsonPropertyName("StatusCode")]
        public long StatusCode
        {
            get; init;
        }

        /// <summary>Gets an error returned by Docker, if any.</summary>
        [JsonPropertyName("Error")]
        public ContainerWaitError? Error
        {
            get; init;
        }
    }

    /// <summary>Contains a Docker container wait error.</summary>
    public sealed class ContainerWaitError
    {
        /// <summary>Gets the error message.</summary>
        [JsonPropertyName("Message")]
        public string? Message
        {
            get; init;
        }
    }
}
