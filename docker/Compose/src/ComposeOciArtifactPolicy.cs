namespace Neotales.Docker.Compose
{

    /// <summary>An explicit OCI Compose reference; tags and digests are never inferred from local paths.</summary>
    public sealed record ComposeOciArtifactReference(string Registry, string Repository, string Reference)
    {

        /// <summary>
        /// Gets a value indicating whether the reference names a digest rather than a tag.
        /// </summary>
        public bool IsDigest
            => this.Reference.Length == 71 && this.Reference.StartsWith("sha256:", StringComparison.Ordinal) && this.Reference[7..].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

        /// <summary>
        /// Parses an `oci://` reference, using latest when neither a tag nor a digest is supplied.
        /// </summary>
        /// <param name="value">
        /// The value the attribute is set to.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeOciArtifactReference Parse(string value)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "oci" || string.IsNullOrWhiteSpace(uri.Authority) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new DockerConfigurationException("OCI Compose reference must use oci://registry/repository:tag or oci://registry/repository@sha256:digest.");
            var path = uri.AbsolutePath.Trim('/');
            var at = path.LastIndexOf('@');
            var colon = path.LastIndexOf(':');
            var separator = at >= 0 ? at : colon > path.LastIndexOf('/') ? colon : -1;
            if (separator == path.Length - 1)
                throw new DockerConfigurationException("OCI Compose reference has an empty tag or digest.");
            var repository = separator < 0 ? path : path[..separator];
            var reference = separator < 0 ? "latest" : path[(separator + 1)..];
            if (at >= 0 && !(reference.Length == 71 && reference.StartsWith("sha256:", StringComparison.Ordinal) && reference[7..].All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f')))
                throw new DockerConfigurationException("OCI Compose digest reference must use a lowercase sha256 digest with 64 hexadecimal characters.");
            if (repository.Split('/').Any(segment => string.IsNullOrWhiteSpace(segment) || segment is "." or ".."))
                throw new DockerConfigurationException("OCI Compose reference has an invalid repository path.");
            return new(uri.Authority, repository, reference);
        }
    }

    /// <summary>Caller-owned allow-list and immutability policy for remote Compose artifacts.</summary>
    public sealed record ComposeOciArtifactPolicy(
        IReadOnlySet<string>? AllowedRegistries = null,
        IReadOnlySet<string>? AllowedRepositories = null,
        bool RequireDigest = true)
    {

        /// <summary>
        /// Throws when the policy does not permit this exact reference.
        /// </summary>
        /// <param name="reference">
        /// The explicit OCI reference, tag or digest. It is never inferred from a local path.
        /// </param>
        public void Validate(ComposeOciArtifactReference reference)
        {
            ArgumentNullException.ThrowIfNull(reference);
            if (this.AllowedRegistries is not null && !this.AllowedRegistries.Contains(reference.Registry))
                throw new DockerConfigurationException($"OCI Compose registry '{reference.Registry}' is not allowed by policy.");
            if (this.AllowedRepositories is not null && !this.AllowedRepositories.Contains(reference.Repository))
                throw new DockerConfigurationException($"OCI Compose repository '{reference.Repository}' is not allowed by policy.");
            if (this.RequireDigest && !reference.IsDigest)
                throw new DockerConfigurationException("OCI Compose policy requires an immutable digest reference.");
        }
    }
}
