using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains a progress update emitted while Docker pulls an image.
    /// </summary>
    public sealed class ImagePullResponse
    {
        /// <summary>Gets the status message.</summary>
        [JsonPropertyName("status")]
        public string? Status
        {
            get; init;
        }

        /// <summary>Gets the image layer identifier.</summary>
        [JsonPropertyName("id")]
        public string? Id
        {
            get; init;
        }

        /// <summary>Gets the raw progress text when available.</summary>
        [JsonPropertyName("progress")]
        public string? Progress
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
