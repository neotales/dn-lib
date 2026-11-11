using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies an image commit from a container.</summary>
    public sealed class ImageCommitParameters
    {
        /// <summary>Gets the source container.</summary>
        public string Container { get; init; } = string.Empty;

        /// <summary>Gets the repository name.</summary>
        public string? Repository
        {
            get; init;
        }

        /// <summary>Gets the repository tag.</summary>
        public string? Tag
        {
            get; init;
        }

        /// <summary>Gets whether to pause the container.</summary>
        public bool? Pause
        {
            get; init;
        }

        /// <summary>Gets image configuration changes.</summary>
        public ImageCommitConfiguration? Configuration
        {
            get; init;
        }

        /// <summary>
        /// Renders ImageCommitParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["container"] = this.Container,
                ["repo"] = this.Repository,
                ["tag"] = this.Tag,
                ["pause"] = this.Pause?.ToString().ToLowerInvariant(),
            };
    }

    /// <summary>Specifies image configuration changes applied during a commit.</summary>
    public sealed class ImageCommitConfiguration
    {
        /// <summary>Gets the image command.</summary>
        [JsonPropertyName("Cmd")]
        public IReadOnlyList<string>? Command
        {
            get; init;
        }

        /// <summary>Gets image environment variables.</summary>
        [JsonPropertyName("Env")]
        public IReadOnlyList<string>? Environment
        {
            get; init;
        }
    }

    /// <summary>Contains the result of committing an image.</summary>
    public sealed class ImageCommitResponse
    {
        /// <summary>Gets the image ID.</summary>
        [JsonPropertyName("Id")]
        public string Id { get; init; } = string.Empty;
    }

    /// <summary>Specifies an image import source.</summary>
    public sealed class ImageImportParameters
    {
        /// <summary>Gets the remote tar archive URL.</summary>
        public string Source { get; init; } = string.Empty;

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

        /// <summary>
        /// Renders ImageImportParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["fromSrc"] = this.Source,
                ["repo"] = this.Repository,
                ["tag"] = this.Tag,
            };
    }
}
