using System.Globalization;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies options for a multiplexed container log stream.
    /// </summary>
    public sealed class ContainerLogsParameters
    {
        /// <summary>Gets whether to follow the log stream.</summary>
        public bool? Follow
        {
            get; init;
        }

        /// <summary>Gets whether standard output is included.</summary>
        public bool? StandardOutput
        {
            get; init;
        }

        /// <summary>Gets whether standard error is included.</summary>
        public bool? StandardError
        {
            get; init;
        }

        /// <summary>Gets whether timestamps are included.</summary>
        public bool? Timestamps
        {
            get; init;
        }

        /// <summary>Gets the maximum number of log lines to return.</summary>
        public int? Tail
        {
            get; init;
        }

        /// <summary>Gets the earliest log timestamp to include.</summary>
        public DateTimeOffset? Since
        {
            get; init;
        }

        /// <summary>Gets the latest log timestamp to include.</summary>
        public DateTimeOffset? Until
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerLogsParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["follow"] = this.Follow?.ToString().ToLowerInvariant(),
                ["stdout"] = this.StandardOutput?.ToString().ToLowerInvariant(),
                ["stderr"] = this.StandardError?.ToString().ToLowerInvariant(),
                ["timestamps"] = this.Timestamps?.ToString().ToLowerInvariant(),
                ["tail"] = this.Tail?.ToString(CultureInfo.InvariantCulture),
                ["since"] = this.Since?.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ["until"] = this.Until?.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            };
        }
    }
}
