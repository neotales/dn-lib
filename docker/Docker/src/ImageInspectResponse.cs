using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains detailed Docker image information.</summary>
    public sealed class ImageInspectResponse
    {
        /// <summary>Gets the image ID.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets repository tags referencing the image.</summary>
        [JsonPropertyName("RepoTags")]
        public IReadOnlyList<string> RepositoryTags { get; init; } = [];

        /// <summary>Gets the image size in bytes.</summary>
        [JsonPropertyName("Size")]
        public long Size
        {
            get; init;
        }

        /// <summary>Gets when the image was created.</summary>
        [JsonPropertyName("Created")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTimeOffset? Created
        {
            get; init;
        }
    }
}
