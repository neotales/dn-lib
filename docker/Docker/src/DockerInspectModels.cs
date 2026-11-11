using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>Identifies a Docker resource supported by the generic inspect endpoint.</summary>
    public enum DockerInspectObjectType
    {
        /// <summary>The Container value.</summary>
        Container,

        /// <summary>The Image value.</summary>
        Image,

        /// <summary>The Network value.</summary>
        Network,

        /// <summary>The Volume value.</summary>
        Volume,

        /// <summary>The Node value.</summary>
        Node,

        /// <summary>The Service value.</summary>
        Service,

        /// <summary>The Task value.</summary>
        Task,

        /// <summary>The Plugin value.</summary>
        Plugin,

        /// <summary>The Secret value.</summary>
        Secret,

        /// <summary>The Config value.</summary>
        Config,
    }

    /// <summary>Controls generic Docker inspection.</summary>
    public sealed class DockerInspectParameters
    {
        /// <summary>Gets a value indicating whether gets or sets whether Docker should calculate container filesystem sizes.</summary>
        public bool IncludeSize
        {
            get; init;
        }

        /// <summary>
        /// Renders DockerInspectParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
            => new Dictionary<string, string?>
            {
                ["size"] = this.IncludeSize ? "true" : null,
            };
    }

    /// <summary>Contains the lossless daemon JSON returned by a generic inspect request.</summary>
    public sealed record DockerInspectResponse(string Id, DockerInspectObjectType ObjectType, JsonElement Value);
}
