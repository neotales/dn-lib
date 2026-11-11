namespace Neotales.Docker.Compose
{

    /// <summary>Small read-only Docker surface used by the Compose capability probe.</summary>
    public interface IComposeCapabilitySource
    {

        /// <summary>
        /// Reads the Engine version endpoint.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<DockerVersionResponse> GetVersionAsync(
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Reads Engine system information, including Swarm membership.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<DockerSystemInfoResponse> GetSystemInfoAsync(
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Inspects Swarm, returning <see langword="null"/> when the Engine is not a Swarm manager or
        /// is not in a Swarm.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<SwarmInspectResponse?> TryInspectSwarmAsync(
            CancellationToken cancellationToken = default);
    }

    /// <summary>Read-only capabilities discovered from a Docker Engine.</summary>
    public sealed record ComposeDockerCapabilities(
        Version ApiVersion,
        Version? MinimumApiVersion,
        string EngineVersion,
        bool SwarmAvailable,
        string? SwarmId,
        bool SwarmManager = false,
        string? LocalNodeState = null);

    /// <summary>Probes Engine and Swarm support without changing daemon state.</summary>
    public sealed class DockerComposeCapabilityProbe
    {
        private readonly IComposeCapabilitySource source;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeCapabilityProbe"/> class. Creates
        /// a probe over an injected, read-only capability source.
        /// </summary>
        /// <param name="source">
        /// The document, node or file the operation reads.
        /// </param>
        public DockerComposeCapabilityProbe(IComposeCapabilitySource source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeCapabilityProbe"/> class. Creates
        /// a probe over an injected, read-only capability source.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        public DockerComposeCapabilityProbe(DockerClient client)
            : this(new DockerClientComposeCapabilitySource(client))
        {
        }

        /// <summary>
        /// Probes what the daemon supports, without changing any of it.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<ComposeDockerCapabilities> ProbeAsync(
            CancellationToken cancellationToken = default)
        {
            var version = await this.source.GetVersionAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!Version.TryParse(version.ApiVersion, out var apiVersion))
            {
                throw new DockerConfigurationException(
                    $"Docker API returned an invalid version '{version.ApiVersion}'.");
            }

            Version? minimumApiVersion = null;
            if (!string.IsNullOrWhiteSpace(version.MinimumApiVersion))
            {
                if (!Version.TryParse(version.MinimumApiVersion, out var parsedMinimum))
                {
                    throw new DockerConfigurationException(
                        $"Docker API returned an invalid minimum version '{version.MinimumApiVersion}'.");
                }

                minimumApiVersion = parsedMinimum;
            }

            var info = await this.source.GetSystemInfoAsync(cancellationToken)
                .ConfigureAwait(false);
            var localState = string.IsNullOrWhiteSpace(info.Swarm?.LocalNodeState)
                ? null
                : info.Swarm.LocalNodeState;
            var controlAvailable = info.Swarm?.ControlAvailable == true;
            var swarm = await this.source.TryInspectSwarmAsync(cancellationToken)
                .ConfigureAwait(false);
            var inSwarm = controlAvailable
                || swarm is not null
                || IsActiveSwarmState(localState);
            return new ComposeDockerCapabilities(
                apiVersion,
                minimumApiVersion,
                version.Version,
                inSwarm,
                swarm?.Id is { Length: > 0 } id ? id : null,
                controlAvailable || swarm is not null,
                localState);
        }

        private static bool IsActiveSwarmState(string? localState)
        {
            return localState is "active" or "pending" or "locked";
        }
    }

    /// <summary>
    /// Reads Engine and Swarm capabilities through a caller-owned client, and changes nothing.
    /// </summary>
    internal sealed class DockerClientComposeCapabilitySource : IComposeCapabilitySource
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerClientComposeCapabilitySource"/> class.
        /// Creates a capability source that reads through a caller-owned client.
        /// </summary>
        /// <param name="client">
        /// The Docker client the operations send their requests through.
        /// </param>
        public DockerClientComposeCapabilitySource(DockerClient client)
        {
            this.client = client ?? throw new ArgumentNullException(nameof(client));
        }

        /// <inheritdoc/>
        public Task<DockerVersionResponse> GetVersionAsync(
            CancellationToken cancellationToken = default)
        {
            return this.client.System.GetVersionAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public Task<DockerSystemInfoResponse> GetSystemInfoAsync(
            CancellationToken cancellationToken = default)
        {
            return this.client.System.GetSystemInfoAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<SwarmInspectResponse?> TryInspectSwarmAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await this.client.Swarm.InspectAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (DockerApiException exception) when (
                exception.StatusCode is
                    System.Net.HttpStatusCode.NotFound or
                    System.Net.HttpStatusCode.BadRequest or
                    System.Net.HttpStatusCode.ServiceUnavailable)
            {
                // GET /swarm returns 404/400 when Swarm is inactive and 503
                // when this node is a worker, not a manager.
                return null;
            }
        }
    }
}
