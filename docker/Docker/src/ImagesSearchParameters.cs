using System.Globalization;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies a Docker registry image search.
    /// </summary>
    public sealed class ImagesSearchParameters
    {
        /// <summary>
        /// Gets the required search term.
        /// </summary>
        public string? Term
        {
            get; init;
        }

        /// <summary>
        /// Gets the maximum number of results to return.
        /// </summary>
        public long? Limit
        {
            get; init;
        }

        /// <summary>
        /// Renders ImagesSearchParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["term"] = this.Term,
                ["limit"] = this.Limit?.ToString(CultureInfo.InvariantCulture),
            };
        }
    }
}
