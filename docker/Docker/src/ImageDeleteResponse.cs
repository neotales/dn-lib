using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains a deleted or untagged image reference.
    /// </summary>
    public sealed class ImageDeleteResponse
    {
        /// <summary>
        /// Gets the ID of an image that was deleted.
        /// </summary>
        [JsonPropertyName("Deleted")]
        public string? Deleted
        {
            get; init;
        }

        /// <summary>
        /// Gets an image reference that was untagged.
        /// </summary>
        [JsonPropertyName("Untagged")]
        public string? Untagged
        {
            get; init;
        }
    }
}
