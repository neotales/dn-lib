using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies how to list Docker images.
    /// </summary>
    public sealed class ImagesListParameters
    {
        /// <summary>
        /// Gets filters in Docker's filter format.
        /// </summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to include intermediary images.
        /// </summary>
        public bool? All
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to calculate shared layer sizes.
        /// </summary>
        public bool? SharedSize
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to include repository digests.
        /// </summary>
        public bool? Digests
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to include platform manifests.
        /// </summary>
        public bool? Manifests
        {
            get; init;
        }

        /// <summary>
        /// Renders ImagesListParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["all"] = this.All?.ToString().ToLowerInvariant(),
                ["shared-size"] = this.SharedSize?.ToString().ToLowerInvariant(),
                ["digests"] = this.Digests?.ToString().ToLowerInvariant(),
                ["manifests"] = this.Manifests?.ToString().ToLowerInvariant(),
                ["filters"] = this.Filters is null
                    ? null
                    : JsonSerializer.Serialize(this.Filters),
            };
        }
    }
}
