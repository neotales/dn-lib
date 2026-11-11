using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies Docker plugin list filters.</summary>
    public sealed class PluginListParameters
    {
        /// <summary>Gets filters in Docker's filter format.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>>? Filters
        {
            get; init;
        }

        /// <summary>
        /// Renders PluginListParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["filters"] = this.Filters is null ? null : JsonSerializer.Serialize(this.Filters) };
    }

    /// <summary>Contains Docker plugin metadata.</summary>
    public sealed class PluginResponse
    {
        /// <summary>Gets the plugin identifier.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;

        /// <summary>Gets the plugin name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets a value indicating whether the plugin is enabled.</summary>
        [JsonPropertyName("Enabled")]
        public bool Enabled
        {
            get; init;
        }

        /// <summary>Gets the plugin configuration.</summary>
        [JsonPropertyName("Config")]
        public PluginConfig? Config
        {
            get; init;
        }
    }

    /// <summary>Contains plugin configuration returned by the Engine.</summary>
    public sealed class PluginConfig
    {
        /// <summary>Gets the plugin description.</summary>
        [JsonPropertyName("Description")]
        public string? Description
        {
            get; init;
        }
    }

    /// <summary>Specifies whether Docker may grant plugin privileges while enabling it.</summary>
    public sealed class PluginEnableParameters
    {
        /// <summary>Gets the enablement timeout in seconds.</summary>
        public long? Timeout
        {
            get; init;
        }

        /// <summary>
        /// Renders PluginEnableParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["timeout"] = this.Timeout?.ToString(CultureInfo.InvariantCulture) };
    }

    /// <summary>Specifies whether Docker may force plugin disablement.</summary>
    public sealed class PluginDisableParameters
    {
        /// <summary>Gets whether to force disablement.</summary>
        public bool? Force
        {
            get; init;
        }

        /// <summary>
        /// Renders PluginDisableParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["force"] = this.Force?.ToString().ToLowerInvariant() };
    }

    /// <summary>Specifies whether Docker may force plugin removal.</summary>
    public sealed class PluginRemoveParameters
    {
        /// <summary>Gets whether to force removal.</summary>
        public bool? Force
        {
            get; init;
        }

        /// <summary>
        /// Renders PluginRemoveParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["force"] = this.Force?.ToString().ToLowerInvariant() };
    }

    /// <summary>Specifies Docker plugin settings to change.</summary>
    public sealed class PluginConfigureParameters
    {
        /// <summary>Gets the plugin setting arguments.</summary>
        [JsonPropertyName("Args")]
        public IReadOnlyList<string> Arguments { get; init; } = [];
    }

    /// <summary>Specifies a Docker plugin installation.</summary>
    public sealed class PluginInstallParameters
    {
        /// <summary>Gets the remote plugin reference.</summary>
        public string Remote { get; init; } = string.Empty;

        /// <summary>Gets the local plugin name.</summary>
        public string? Name
        {
            get; init;
        }

        /// <summary>Gets accepted plugin privileges.</summary>
        public IReadOnlyList<PluginPrivilege> Privileges { get; init; } = [];

        /// <summary>
        /// Renders PluginInstallParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["remote"] = this.Remote, ["name"] = this.Name };
    }

    /// <summary>Specifies a Docker plugin upgrade.</summary>
    public sealed class PluginUpgradeParameters
    {
        /// <summary>Gets the remote plugin reference.</summary>
        public string Remote { get; init; } = string.Empty;

        /// <summary>Gets accepted plugin privileges.</summary>
        public IReadOnlyList<PluginPrivilege> Privileges { get; init; } = [];

        /// <summary>
        /// Renders PluginUpgradeParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?> { ["remote"] = this.Remote };
    }

    /// <summary>Describes a plugin privilege.</summary>
    public sealed class PluginPrivilege
    {
        /// <summary>Gets the privilege name.</summary>
        [JsonPropertyName("Name")]
        public string Name { get; init; } = string.Empty;

        /// <summary>Gets the privilege description.</summary>
        [JsonPropertyName("Description")]
        public string? Description
        {
            get; init;
        }

        /// <summary>Gets accepted values.</summary>
        [JsonPropertyName("Value")]
        public IReadOnlyList<string> Values { get; init; } = [];
    }

    /// <summary>Contains Docker plugin transfer progress.</summary>
    public sealed class PluginProgressResponse
    {
        /// <summary>Gets the current status text.</summary>
        [JsonPropertyName("status")]
        public string? Status
        {
            get; init;
        }

        /// <summary>Gets an error reported by Docker.</summary>
        [JsonPropertyName("error")]
        public string? Error
        {
            get; init;
        }
    }
}
