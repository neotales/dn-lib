using System.Text;
using System.Text.Json;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies options for building an image from a tarred build context.
    /// </summary>
    public sealed class ImageBuildParameters
    {
        /// <summary>Gets the Dockerfile path relative to the build context.</summary>
        public string? Dockerfile
        {
            get; init;
        }

        /// <summary>Gets the optional image tag.</summary>
        public string? Tag
        {
            get; init;
        }

        /// <summary>Gets the optional build stage target.</summary>
        public string? Target
        {
            get; init;
        }

        /// <summary>Gets the optional target platform.</summary>
        public string? Platform
        {
            get; init;
        }

        /// <summary>Gets whether Docker bypasses its build cache.</summary>
        public bool? NoCache
        {
            get; init;
        }

        /// <summary>Gets whether Docker pulls base images.</summary>
        public bool? Pull
        {
            get; init;
        }

        /// <summary>Gets whether intermediate containers are removed after a successful build.</summary>
        public bool? RemoveIntermediateContainers
        {
            get; init;
        }

        /// <summary>Gets whether intermediate containers are removed after a failed build.</summary>
        public bool? ForceRemoveIntermediateContainers
        {
            get; init;
        }

        /// <summary>Gets whether build output is suppressed.</summary>
        public bool? Quiet
        {
            get; init;
        }

        /// <summary>Gets build arguments passed to Docker as JSON.</summary>
        public IReadOnlyDictionary<string, string>? BuildArguments
        {
            get; init;
        }

        /// <summary>Gets image labels passed to Docker as JSON.</summary>
        public IReadOnlyDictionary<string, string>? Labels
        {
            get; init;
        }

        /// <summary>Gets cache image hints passed to Docker as JSON.</summary>
        public IReadOnlyList<string>? CacheFrom
        {
            get; init;
        }

        /// <summary>
        /// Gets registry credentials keyed by registry server address for base image pulls.
        /// </summary>
        public IReadOnlyDictionary<string, RegistryAuthentication>? RegistryCredentials
        {
            get; init;
        }

        /// <summary>
        /// Renders ImageBuildParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["dockerfile"] = this.Dockerfile,
                ["t"] = this.Tag,
                ["target"] = this.Target,
                ["platform"] = this.Platform,
                ["nocache"] = this.NoCache?.ToString().ToLowerInvariant(),
                ["pull"] = this.Pull?.ToString().ToLowerInvariant(),
                ["rm"] = this.RemoveIntermediateContainers?.ToString().ToLowerInvariant(),
                ["forcerm"] = this.ForceRemoveIntermediateContainers?.ToString().ToLowerInvariant(),
                ["q"] = this.Quiet?.ToString().ToLowerInvariant(),
                ["buildargs"] = this.BuildArguments is null ? null : JsonSerializer.Serialize(this.BuildArguments),
                ["labels"] = this.Labels is null ? null : JsonSerializer.Serialize(this.Labels),
                ["cachefrom"] = this.CacheFrom is null ? null : JsonSerializer.Serialize(this.CacheFrom),
            };
        }

        /// <summary>
        /// Renders the build options as the HTTP headers the Engine's `POST /build` path takes.
        /// </summary>
        /// <returns>The headers, in the spelling the Engine's build path expects.</returns>
        internal IReadOnlyDictionary<string, string>? ToHeaders()
        {
            if (this.RegistryCredentials is null || this.RegistryCredentials.Count == 0)
                return null;

            return new Dictionary<string, string>
            {
                ["X-Registry-Config"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this.RegistryCredentials))),
            };
        }
    }
}
