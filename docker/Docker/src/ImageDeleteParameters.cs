namespace Neotales.Docker
{

    /// <summary>
    /// Specifies options for deleting a Docker image.
    /// </summary>
    public sealed class ImageDeleteParameters
    {
        /// <summary>
        /// Gets whether to force deletion of an image used by a container.
        /// </summary>
        public bool? Force
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to retain untagged parent images.
        /// </summary>
        public bool? NoPrune
        {
            get; init;
        }

        /// <summary>
        /// Renders ImageDeleteParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["force"] = this.Force?.ToString().ToLowerInvariant(),
                ["noprune"] = this.NoPrune?.ToString().ToLowerInvariant(),
            };
        }
    }
}
