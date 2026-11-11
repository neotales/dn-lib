namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class ExecOperations : IExecOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="ExecOperations"/> class.
        /// <para>
        /// the operations for the Engine's exec instance endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public ExecOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public Task<ExecCreateResponse> CreateExecAsync(
            string containerId,
            ExecCreateParameters parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(containerId);
            ArgumentNullException.ThrowIfNull(parameters);
            if (parameters.Command.Count == 0 || parameters.Command.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("A non-empty command is required.", nameof(parameters));

            return this.client.SendAsync<ExecCreateResponse>(
                HttpMethod.Post,
                $"containers/{Uri.EscapeDataString(containerId)}/exec",
                null,
                parameters,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ExecInspectResponse> InspectExecAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendAsync<ExecInspectResponse>(HttpMethod.Get, $"exec/{Uri.EscapeDataString(id)}/json", cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> StartExecAsync(
            string id,
            ExecStartParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return this.client.SendMultiplexedStreamAsync(
                HttpMethod.Post,
                $"exec/{Uri.EscapeDataString(id)}/start",
                null,
                parameters ?? new ExecStartParameters(),
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<DockerAttachment> StartExecInteractiveAsync(
            string id,
            ExecStartParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            parameters ??= new ExecStartParameters();
            return this.client.OpenHijackedStreamAsync(HttpMethod.Post, $"exec/{Uri.EscapeDataString(id)}/start", null, parameters, multiplexed: parameters.Tty != true, cancellationToken);
        }

        /// <inheritdoc/>
        public Task ResizeExecTtyAsync(string id, ContainerResizeParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendAsync(HttpMethod.Post, $"exec/{Uri.EscapeDataString(id)}/resize", parameters.ToQuery(), cancellationToken);
        }
    }
}
