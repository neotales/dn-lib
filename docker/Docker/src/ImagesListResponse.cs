using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Contains summary information returned by <c>GET /images/json</c>.
    /// </summary>
    public sealed class ImagesListResponse
    {
        /// <summary>
        /// Gets the content-addressable image ID.
        /// </summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>
        /// Gets the parent image ID.
        /// </summary>
        [JsonPropertyName("ParentId")]
        public string ParentId { get; init; } = string.Empty;

        /// <summary>
        /// Gets repository tags that reference the image.
        /// </summary>
        [JsonPropertyName("RepoTags")]
        public IReadOnlyList<string> RepositoryTags { get; init; } = [];

        /// <summary>
        /// Gets repository digests that reference the image.
        /// </summary>
        [JsonPropertyName("RepoDigests")]
        public IReadOnlyList<string> RepositoryDigests { get; init; } = [];

        /// <summary>
        /// Gets when the image was created as a Unix timestamp.
        /// </summary>
        [JsonPropertyName("Created")]
        public long Created
        {
            get; init;
        }

        /// <summary>
        /// Gets the total image size in bytes.
        /// </summary>
        [JsonPropertyName("Size")]
        public long Size
        {
            get; init;
        }

        /// <summary>
        /// Gets the size of layers shared with other images in bytes.
        /// </summary>
        [JsonPropertyName("SharedSize")]
        public long SharedSize
        {
            get; init;
        }

        /// <summary>
        /// Gets the number of containers using the image.
        /// </summary>
        [JsonPropertyName("Containers")]
        public long Containers
        {
            get; init;
        }

        /// <summary>
        /// Gets the image labels.
        /// </summary>
        [JsonPropertyName("Labels")]
        public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();
    }
}
