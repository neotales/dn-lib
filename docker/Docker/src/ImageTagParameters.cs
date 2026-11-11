namespace Neotales.Docker
{

    /// <summary>Specifies a Docker image tag.</summary>
    public sealed class ImageTagParameters
    {
        /// <summary>Gets the target repository.</summary>
        public string? Repository
        {
            get; init;
        }

        /// <summary>Gets the target tag.</summary>
        public string? Tag
        {
            get; init;
        }

        /// <summary>Gets whether Docker overwrites an existing tag.</summary>
        public bool? Force
        {
            get; init;
        }

        /// <summary>
        /// Renders ImageTagParameters as the query string the Engine expects, omitting anything the
        /// caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["repo"] = this.Repository,
                ["tag"] = this.Tag,
                ["force"] = this.Force?.ToString().ToLowerInvariant(),
            };
        }
    }
}
