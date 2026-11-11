using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Contains the result of pruning unused images.</summary>
    public sealed class ImagePruneResponse
    {
        /// <summary>Gets deleted and untagged image references.</summary>
        [JsonPropertyName("ImagesDeleted")]
        public IReadOnlyList<ImageDeleteResponse> ImagesDeleted { get; init; } = [];

        /// <summary>Gets reclaimed image space in bytes.</summary>
        [JsonPropertyName("SpaceReclaimed")]
        public long SpaceReclaimed
        {
            get; init;
        }
    }
}
