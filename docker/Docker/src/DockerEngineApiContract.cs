namespace Neotales.Docker
{

    /// <summary>Records the reviewed Docker Engine API surface supported by this package.</summary>
    internal static class DockerEngineApiContract
    {
        // Moby's official API release cut for api/docs/v1.56.yaml.

        /// <summary>
        /// The commit of the Engine's OpenAPI document this client was written against.
        /// </summary>
        internal const string OpenApiSpecificationRevision = "20beedbee6f675d25dfa6781d3eef752b1bf8d7d";

        /// <summary>
        /// The highest Engine API version this client asks for.
        /// </summary>
        internal static readonly Version MaximumVersion = new(1, 56);

        // Keep this in lockstep with DockerClient's public operation properties.

        /// <summary>
        /// The endpoint families this client implements, in the order a caller reads them.
        /// </summary>
        internal static readonly string[] SupportedOperationFamilies =
        [
            nameof(DockerClient.System),
            nameof(DockerClient.Inspect),
            nameof(DockerClient.Containers),
            nameof(DockerClient.Images),
            nameof(DockerClient.Exec),
            nameof(DockerClient.Networks),
            nameof(DockerClient.Volumes),
            nameof(DockerClient.Configs),
            nameof(DockerClient.Secrets),
            nameof(DockerClient.Tasks),
            nameof(DockerClient.Distribution),
            nameof(DockerClient.Plugins),
            nameof(DockerClient.Swarm),
            nameof(DockerClient.Sessions),
        ];

        // All omitted v1.56 operations must remain linked to a tracked issue.

        /// <summary>
        /// The endpoints a newer Engine added after this client was written, with the version each
        /// arrived in.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, int> DeferredOperations = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["WebSocket container attach transport"] = 311,
        };
    }
}
