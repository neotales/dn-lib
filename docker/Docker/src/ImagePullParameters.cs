using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies an image to pull from a registry.
    /// </summary>
    public sealed class ImagePullParameters
    {
        /// <summary>
        /// Gets the repository name to pull.
        /// </summary>
        public string? FromImage
        {
            get; init;
        }

        /// <summary>
        /// Gets the optional image tag.
        /// </summary>
        public string? Tag
        {
            get; init;
        }

        /// <summary>
        /// Gets the optional target platform.
        /// </summary>
        public string? Platform
        {
            get; init;
        }

        /// <summary>
        /// Gets optional registry authentication.
        /// </summary>
        public RegistryAuthentication? Authentication
        {
            get; init;
        }

        /// <summary>
        /// Renders ImagePullParameters as the query string the Engine expects, omitting anything the
        /// caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["fromImage"] = this.FromImage,
                ["tag"] = this.Tag,
                ["platform"] = this.Platform,
            };
        }
    }

    /// <summary>
    /// Provides credentials or tokens for a Docker registry.
    /// </summary>
    public sealed class RegistryAuthentication
    {
        /// <summary>Gets the registry user name.</summary>
        [JsonPropertyName("username")]
        public string? Username
        {
            get; init;
        }

        /// <summary>Gets the registry password.</summary>
        [JsonPropertyName("password")]
        public string? Password
        {
            get; init;
        }

        /// <summary>Gets the registry server address.</summary>
        [JsonPropertyName("serveraddress")]
        public string? ServerAddress
        {
            get; init;
        }

        /// <summary>Gets an identity token supplied by the registry.</summary>
        [JsonPropertyName("identitytoken")]
        public string? IdentityToken
        {
            get; init;
        }

        /// <summary>Gets a registry token supplied by the registry.</summary>
        [JsonPropertyName("registrytoken")]
        public string? RegistryToken
        {
            get; init;
        }

        /// <summary>
        /// Renders the authentication as a single header value, without a scheme or a host.
        /// </summary>
        /// <returns>The single header value the Engine expects.</returns>
        internal string ToHeaderValue()
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this)));
        }
    }
}
