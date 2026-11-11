namespace Neotales.Docker.Compose
{

    /// <summary>Minimal Swarm write surface used only by the explicit Swarm executor.</summary>
    public interface IComposeSwarmEngine
    {

        /// <summary>
        /// Lists the overlay networks the Swarm knows about.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<NetworkResponse>> ListNetworksAsync(NetworkListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates an overlay network for a stack.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<NetworkCreateResponse> CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Lists the Swarm configs.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<ConfigResponse>> ListConfigsAsync(ConfigListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates a Swarm config from material bytes.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<ConfigCreateResponse> CreateConfigAsync(ConfigCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Lists the Swarm secrets.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<SecretResponse>> ListSecretsAsync(SecretListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates a Swarm secret from material bytes.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<SecretCreateResponse> CreateSecretAsync(SecretCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates a Swarm service from a planned specification.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<SwarmServiceCreateResponse> CreateServiceAsync(SwarmServiceCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Reads a Swarm service's full state, including its resource version.
        /// </summary>
        /// <param name="id">
        /// The engine-assigned identifier.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<SwarmServiceResponse> InspectServiceAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>
        /// Lists the Swarm services.
        /// </summary>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<IList<SwarmServiceResponse>> ListServicesAsync(SwarmServiceListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Updates a Swarm service from a planned specification, based on the version it was read at.
        /// </summary>
        /// <param name="id">
        /// The engine-assigned identifier.
        /// </param>
        /// <param name="version">
        /// The resource version an update is based on, so a concurrent change is refused rather than
        /// overwritten.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
            string id,
            long version,
            SwarmServiceCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Streams a Swarm service's task logs, which is where a service's output actually is.
        /// </summary>
        /// <param name="id">
        /// The engine-assigned identifier.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Removes a Swarm service.
        /// </summary>
        /// <param name="id">
        /// The engine-assigned identifier.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default);
    }

    /// <summary>A created Swarm service with its Compose service identity.</summary>
    public sealed record ComposeSwarmServiceResult(
        string Service,
        string Id,
        bool Created = false,
        string? ResourceName = null);

    /// <summary>A task-log frame retaining both Compose service and Engine service identity.</summary>
    public sealed record ComposeSwarmLogFrame(string Service, string ServiceId, ContainerLogFrame Frame);

    /// <summary>
    /// Executes an explicit <see cref="ComposeSwarmPlan"/>. This type is separate
    /// from <see cref="DockerComposeExecutor"/> so local ApplyAsync cannot deploy
    /// a Swarm service by accident.
    /// </summary>
    public sealed class DockerComposeSwarmExecutor
    {
        private readonly IComposeSwarmEngine engine;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerComposeSwarmExecutor"/> class.
        /// </summary>
        /// <param name="engine">
        /// The Engine or Swarm surface the operation runs against.
        /// </param>
        public DockerComposeSwarmExecutor(IComposeSwarmEngine engine)
        {
            this.engine = engine ?? throw new ArgumentNullException(nameof(engine));
        }

        /// <summary>
        /// Applies a Swarm plan, creating the services it names and updating the ones that already
        /// exist.
        /// </summary>
        /// <param name="plan">
        /// The plan the operation belongs to.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<IReadOnlyList<ComposeSwarmServiceResult>> ApplyAsync(ComposeSwarmPlan plan, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(plan);
            var created = new List<ComposeSwarmServiceResult>();
            try
            {
                foreach (var service in plan.Services)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var response = await this.engine.CreateServiceAsync(service.Parameters, cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(response.Id))
                        throw new DockerConfigurationException($"Swarm service '{service.Service}' was created without an ID.");
                    created.Add(new(
                        service.Service,
                        response.Id,
                        true,
                        service.Parameters.Name));
                }

                return created;
            }
            catch
            {
                foreach (var service in created.AsEnumerable().Reverse())
                {
                    try
                    {
                        await this.engine.RemoveServiceAsync(service.Id, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    { /* Preserve the original create failure; only IDs created above are eligible for cleanup. */
                    }
                }

                throw;
            }
        }

        /// <summary>
        /// Removes every service, network, config and secret the stack owns.
        /// </summary>
        /// <param name="services">
        /// The services the operation addresses, by name.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// A task that completes when the operation has finished.
        /// </returns>
        public async Task DownAsync(
            IReadOnlyList<ComposeSwarmServiceResult> services,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(services);
            foreach (var service in services.Reverse())
                await this.engine.RemoveServiceAsync(service.Id, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Applies a new Swarm plan, rolling each changed service forward.
        /// </summary>
        /// <param name="existing">
        /// The services already in the stack, keyed by their parameterised name.
        /// </param>
        /// <param name="desired">
        /// The replica count each service should be left at.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async Task<SwarmServiceUpdateResponse> UpdateAsync(
            ComposeSwarmServiceResult existing,
            ComposeSwarmServicePlan desired,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(existing);
            ArgumentNullException.ThrowIfNull(desired);
            if (!string.Equals(existing.Service, desired.Service, StringComparison.Ordinal))
                throw new DockerConfigurationException("A Swarm update must keep the same Compose service identity.");
            var current = await this.engine.InspectServiceAsync(existing.Id, cancellationToken).ConfigureAwait(false);
            var version = current.Version?.Index ?? throw new DockerConfigurationException($"Swarm service '{existing.Service}' has no resource version.");
            return await this.engine.UpdateServiceAsync(existing.Id, version, desired.Parameters, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Streams the merged logs of a deployed service's tasks.
        /// </summary>
        /// <param name="service">
        /// The service name, resolved exactly as the document spelled it.
        /// </param>
        /// <param name="parameters">
        /// The Engine request parameters. Null sends the request the Engine treats as its own default.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the operation. A cancelled operation stops before the next Engine request rather
        /// than leaving a container half created.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public async IAsyncEnumerable<ComposeSwarmLogFrame> GetLogsAsync(
            ComposeSwarmServiceResult service,
            ContainerLogsParameters? parameters = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(service);
            parameters ??= new ContainerLogsParameters { StandardOutput = true, StandardError = true };
            await foreach (var frame in this.engine.GetServiceLogsAsync(service.Id, parameters, cancellationToken).ConfigureAwait(false))
                yield return new ComposeSwarmLogFrame(service.Service, service.Id, frame);
        }
    }

    /// <summary>Adapts the Docker Engine client to the explicit Compose Swarm executor.</summary>
    public sealed class DockerClientComposeSwarmEngine : IComposeSwarmEngine
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DockerClientComposeSwarmEngine"/> class.
        /// </summary>
        /// <param name="dockerClient">The engine client the operation runs through.</param>
        public DockerClientComposeSwarmEngine(DockerClient dockerClient)
        {
            this.client = dockerClient ?? throw new ArgumentNullException(nameof(dockerClient));
        }

        private readonly DockerClient client;

        /// <inheritdoc/>
        public Task<IList<NetworkResponse>> ListNetworksAsync(NetworkListParameters? parameters = null, CancellationToken cancellationToken = default)
            => this.client.Networks.ListNetworksAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<NetworkCreateResponse> CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken = default)
            => this.client.Networks.CreateNetworkAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<IList<ConfigResponse>> ListConfigsAsync(ConfigListParameters? parameters = null, CancellationToken cancellationToken = default)
            => this.client.Configs.ListConfigsAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<ConfigCreateResponse> CreateConfigAsync(ConfigCreateParameters parameters, CancellationToken cancellationToken = default)
            => this.client.Configs.CreateConfigAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<IList<SecretResponse>> ListSecretsAsync(SecretListParameters? parameters = null, CancellationToken cancellationToken = default)
            => this.client.Secrets.ListSecretsAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<SecretCreateResponse> CreateSecretAsync(SecretCreateParameters parameters, CancellationToken cancellationToken = default)
            => this.client.Secrets.CreateSecretAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<SwarmServiceCreateResponse> CreateServiceAsync(SwarmServiceCreateParameters parameters, CancellationToken cancellationToken = default)
            => this.client.Swarm.CreateServiceAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<SwarmServiceResponse> InspectServiceAsync(string id, CancellationToken cancellationToken = default)
            => this.client.Swarm.InspectServiceAsync(id, cancellationToken);

        /// <inheritdoc/>
        public Task<IList<SwarmServiceResponse>> ListServicesAsync(SwarmServiceListParameters? parameters = null, CancellationToken cancellationToken = default)
            => this.client.Swarm.ListServicesAsync(parameters, cancellationToken);

        /// <inheritdoc/>
        public Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
            string id,
            long version,
            SwarmServiceCreateParameters parameters,
            CancellationToken cancellationToken = default)
            => this.client.Swarm.UpdateServiceAsync(id, version, parameters, cancellationToken);

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default)
            => this.client.Swarm.GetServiceLogsAsync(id, parameters, cancellationToken);

        /// <inheritdoc/>
        public Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default)
            => this.client.Swarm.RemoveServiceAsync(id, cancellationToken);
    }
}
