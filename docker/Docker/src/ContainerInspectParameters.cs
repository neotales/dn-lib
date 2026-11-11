namespace Neotales.Docker
{

    /// <summary>
    /// Specifies options for inspecting a Docker container.
    /// </summary>
    public sealed class ContainerInspectParameters
    {
        /// <summary>
        /// Gets whether to include filesystem size information.
        /// </summary>
        public bool? IncludeSize
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerInspectParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["size"] = this.IncludeSize?.ToString().ToLowerInvariant(),
            };
        }
    }
}
