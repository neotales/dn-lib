using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies images to export as a tar archive.
    /// </summary>
    public sealed class ImageSaveParameters
    {
        /// <summary>
        /// Gets the image names or IDs to export.
        /// </summary>
        public IReadOnlyList<string> Names { get; init; } = [];

        /// <summary>
        /// Gets the optional target platform.
        /// </summary>
        public string? Platform
        {
            get; init;
        }

        /// <summary>
        /// Renders ImageSaveParameters as the query string the Engine expects, omitting anything the
        /// caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["names"] = JsonSerializer.Serialize(this.Names),
                ["platform"] = this.Platform,
            };
        }
    }
}
