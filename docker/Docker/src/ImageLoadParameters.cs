namespace Neotales.Docker
{

    /// <summary>
    /// Specifies options for loading images from a tar archive.
    /// </summary>
    public sealed class ImageLoadParameters
    {
        /// <summary>
        /// Gets whether Docker suppresses load progress output.
        /// </summary>
        public bool? Quiet
        {
            get; init;
        }

        /// <summary>
        /// Renders ImageLoadParameters as the query string the Engine expects, omitting anything the
        /// caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["quiet"] = this.Quiet?.ToString().ToLowerInvariant(),
            };
        }
    }
}
