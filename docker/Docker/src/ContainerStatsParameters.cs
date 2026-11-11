namespace Neotales.Docker
{

    /// <summary>Specifies options for container statistics.</summary>
    public sealed class ContainerStatsParameters
    {
        /// <summary>Gets whether Docker continuously streams statistics.</summary>
        public bool? Stream
        {
            get; init;
        }

        /// <summary>Gets whether Docker returns a single raw statistics sample.</summary>
        public bool? OneShot
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerStatsParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["stream"] = this.Stream?.ToString().ToLowerInvariant(),
                ["one-shot"] = this.OneShot?.ToString().ToLowerInvariant(),
            };
        }
    }
}
