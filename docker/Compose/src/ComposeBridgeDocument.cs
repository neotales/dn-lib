using System.Text.Json;
using System.Text.Json.Serialization;

using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Bridge model owned by this repository. This is not a Kubernetes
    /// manifest and does not claim Kubernetes parity.
    /// <c>apiVersion</c> is <c>neotales.compose/v1</c> and <c>kind</c> is
    /// <c>ComposeBridge</c>. Services are deployment-shaped: name, image,
    /// replicas (<c>deploy.replicas</c> or 1), environment, published
    /// ports, and volume names. Networks and named volumes are the names
    /// declared in the Compose file.
    /// </summary>
    /// <param name="ApiVersion">
    /// The bridge model version, so a consumer can tell the shape apart from the Compose document's
    /// own `version`.
    /// </param>
    /// <param name="Kind">
    /// What kind of thing this document is, so a consumer can reject a bake file without inspecting
    /// it.
    /// </param>
    /// <param name="Services">
    /// The services, in dependency order.
    /// </param>
    /// <param name="Networks">
    /// The networks the services attach to.
    /// </param>
    /// <param name="Volumes">
    /// The volumes the services mount.
    /// </param>
    public sealed record ComposeBridgeDocument(
        string ApiVersion,
        string Kind,
        IReadOnlyList<ComposeBridgeService> Services,
        IReadOnlyList<ComposeBridgeNetwork> Networks,
        IReadOnlyList<ComposeBridgeVolume> Volumes)
    {
        /// <summary>The bridge document <c>apiVersion</c>.</summary>
        public const string CurrentApiVersion = "neotales.compose/v1";

        /// <summary>The bridge document <c>kind</c>.</summary>
        public const string CurrentKind = "ComposeBridge";

        private static readonly JsonSerializerOptions jsonOptions = new()
        {
            WriteIndented = true,
            NewLine = "\n",
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private static readonly ISerializer yamlSerializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .DisableAliases()
            .Build();

        /// <summary>Renders this bridge model as indented JSON.</summary>
        /// <returns>The JSON text.</returns>
        public string ToJson()
            => JsonSerializer.Serialize(this, jsonOptions);

        /// <summary>Renders this bridge model as YAML.</summary>
        /// <returns>The YAML text.</returns>
        public string ToYaml()
            => yamlSerializer.Serialize(this);
    }

    /// <summary>
    /// Deployment-shaped service in a <see cref="ComposeBridgeDocument"/>.
    /// </summary>
    /// <param name="Name">
    /// The Compose attribute name, or the name of the resource the value belongs to.
    /// </param>
    /// <param name="Image">
    /// The image reference, including any tag or digest.
    /// </param>
    /// <param name="Replicas">
    /// The replica count the service asks for.
    /// </param>
    /// <param name="Environment">
    /// The environment variables the service is given, already expanded.
    /// </param>
    /// <param name="Ports">
    /// The port mappings, already resolved from the short and long forms.
    /// </param>
    /// <param name="Volumes">
    /// The mounts, already classified as bind, volume or tmpfs.
    /// </param>
    public sealed record ComposeBridgeService(
        string Name,
        string? Image,
        int Replicas,
        IReadOnlyDictionary<string, string?> Environment,
        IReadOnlyList<ComposeBridgePort> Ports,
        IReadOnlyList<string> Volumes);

    /// <summary>A published port on a bridge service.</summary>
    public sealed record ComposeBridgePort(
        int Published,
        int Target,
        string Protocol,
        string? HostIp);

    /// <summary>A network name declared in the Compose file.</summary>
    public sealed record ComposeBridgeNetwork(string Name);

    /// <summary>A named volume declared in the Compose file.</summary>
    public sealed record ComposeBridgeVolume(string Name);
}
