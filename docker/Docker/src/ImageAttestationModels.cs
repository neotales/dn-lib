using System.Text.Json;
using System.Text.Json.Serialization;

namespace Neotales.Docker
{
    /// <summary>Selects Engine image attestations. Requires API 1.55 or later and the containerd image store.</summary>
    public sealed class ImageAttestationParameters
    {
        /// <summary>Gets the OCI platform object to JSON-encode, for example os=linux and architecture=amd64. Null selects the daemon's host platform.</summary>
        public JsonElement? Platform
        {
            get; init;
        }

        /// <summary>Gets predicate type URIs to accept, sent as repeated type parameters. An empty list accepts all types.</summary>
        public IReadOnlyList<string> PredicateTypes { get; init; } = [];

        /// <summary>Gets a value indicating whether to retrieve statement bodies. False returns only descriptors and predicate types.</summary>
        public bool IncludeStatement
        {
            get; init;
        }

        /// <summary>Encodes the platform and repeated predicate filters without flattening their wire shape.</summary>
        /// <returns>The ordered query parameters.</returns>
        internal IEnumerable<KeyValuePair<string, string?>> ToQuery()
        {
            var query = new List<KeyValuePair<string, string?>>();
            if (this.Platform is { } platform)
            {
                if (platform.ValueKind != JsonValueKind.Object)
                    throw new DockerConfigurationException("The attestation platform must be an OCI platform JSON object.");
                query.Add(new("platform", platform.GetRawText()));
            }

            foreach (var type in this.PredicateTypes)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(type);
                query.Add(new("type", type));
            }

            query.Add(new("statement", this.IncludeStatement ? "true" : "false"));
            return query;
        }
    }

    /// <summary>An Engine-reported in-toto statement. Content is inspectable, not a verified signature or a trust decision.</summary>
    public sealed class ImageAttestationStatement
    {
        /// <summary>Gets the attestation blob's OCI descriptor.</summary>
        [JsonPropertyName("Descriptor")]
        public DockerImageDescriptor Descriptor { get; init; } = new();

        /// <summary>Gets the in-toto predicate type URI, such as a SLSA provenance or SPDX document type.</summary>
        [JsonPropertyName("PredicateType")]
        public string PredicateType { get; init; } = string.Empty;

        /// <summary>Gets the lossless statement JSON, or null when bodies were not requested.</summary>
        [JsonPropertyName("Statement")]
        public JsonElement? Statement
        {
            get; init;
        }
    }
}
