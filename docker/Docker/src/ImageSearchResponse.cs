using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains an image search result returned by a Docker registry.
    /// </summary>
    public sealed class ImageSearchResponse
    {
        /// <summary>
        /// Gets the repository name.
        /// </summary>
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>
        /// Gets the repository description.
        /// </summary>
        [JsonPropertyName("description")]
        public string Description { get; init; } = string.Empty;

        /// <summary>
        /// Gets the number of repository stars.
        /// </summary>
        [JsonPropertyName("star_count")]
        public long StarCount
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the repository is official.
        /// </summary>
        [JsonPropertyName("is_official")]
        public bool IsOfficial
        {
            get; init;
        }

        /// <summary>
        /// Gets a value indicating whether the repository is automated.
        /// </summary>
        [JsonPropertyName("is_automated")]
        public bool IsAutomated
        {
            get; init;
        }
    }
}
