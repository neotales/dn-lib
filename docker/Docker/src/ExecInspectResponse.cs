using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains Docker exec instance state.</summary>
    public sealed class ExecInspectResponse
    {
        /// <summary>Gets the exec instance ID.</summary>
        [JsonPropertyName("ID")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets a value indicating whether the exec instance is still running.</summary>
        [JsonPropertyName("Running")]
        public bool Running
        {
            get; init;
        }

        /// <summary>Gets the exit code after execution completes.</summary>
        [JsonPropertyName("ExitCode")]
        public long ExitCode
        {
            get; init;
        }
    }
}
