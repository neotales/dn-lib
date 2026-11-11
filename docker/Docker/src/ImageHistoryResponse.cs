using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains an image layer history entry.</summary>
    public sealed class ImageHistoryResponse
    {
        /// <summary>Gets the layer image ID.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets when the layer was created, as a Unix timestamp.</summary>
        [JsonPropertyName("Created")]
        public long Created
        {
            get; init;
        }

        /// <summary>Gets the command that created the layer.</summary>
        [JsonPropertyName("CreatedBy")]
        public string CreatedBy { get; init; } = string.Empty;

        /// <summary>Gets the layer size in bytes.</summary>
        [JsonPropertyName("Size")]
        public long Size
        {
            get; init;
        }

        /// <summary>Gets an optional comment recorded with the layer.</summary>
        [JsonPropertyName("Comment")]
        public string Comment { get; init; } = string.Empty;
    }
}
