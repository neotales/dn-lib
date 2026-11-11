using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>Specifies filters for pruning unused images.</summary>
    public sealed class ImagePruneParameters
    {
        /// <summary>Gets docker image prune filters.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders ImagePruneParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
        }
    }
}
