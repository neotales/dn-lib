namespace Neotales.Docker
{

    /// <summary>Specifies options for pushing a Docker image.</summary>
    public sealed class ImagePushParameters
    {
        /// <summary>Gets the tag to push.</summary>
        public string? Tag
        {
            get; init;
        }

        /// <summary>Gets optional registry authentication.</summary>
        public RegistryAuthentication? Authentication
        {
            get; init;
        }

        /// <summary>
        /// Renders ImagePushParameters as the query string the Engine expects, omitting anything the
        /// caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["tag"] = this.Tag };
        }
    }
}
