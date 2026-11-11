using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains a progress update emitted while Docker builds an image.
    /// </summary>
    public sealed class ImageBuildResponse
    {
        /// <summary>Gets a textual progress message.</summary>
        [JsonPropertyName("stream")]
        public string? Stream
        {
            get; init;
        }

        /// <summary>Gets the build status message.</summary>
        [JsonPropertyName("status")]
        public string? Status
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
