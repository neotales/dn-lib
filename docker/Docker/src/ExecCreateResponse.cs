using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains a Docker exec instance ID.</summary>
    public sealed class ExecCreateResponse
    {
        /// <summary>Gets the exec instance ID.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;
    }
}
