using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains a progress update emitted while Docker loads an image archive.
    /// </summary>
    public sealed class ImageLoadResponse
    {
        /// <summary>Gets a textual progress message.</summary>
        [JsonPropertyName("stream")]
        public string? Stream
        {
            get; init;
        }

        /// <summary>Gets an error reported by the daemon.</summary>
        [JsonPropertyName("error")]
        public string? Error
        {
            get; init;
        }
    }
}
