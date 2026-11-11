using System.Globalization;
using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies how to list Docker containers.
    /// </summary>
    public sealed class ContainersListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to include stopped containers.
        /// </summary>
        public bool? All
        {
            get; init;
        }

        /// <summary>
        /// Gets the maximum number of containers to return.
        /// </summary>
        public long? Limit
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to include container size information.
        /// </summary>
        public bool? Size
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainersListParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["all"] = this.All?.ToString().ToLowerInvariant(),
                ["limit"] = this.Limit?.ToString(CultureInfo.InvariantCulture),
                ["size"] = this.Size?.ToString().ToLowerInvariant(),
                ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters),
            };
        }
    }
}
