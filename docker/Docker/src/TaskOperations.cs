namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class TaskOperations : ITaskOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="TaskOperations"/> class.
        /// <para>
        /// the operations for the Engine's swarm task endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public TaskOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<IList<TaskResponse>> ListTasksAsync(TaskListParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            var tasks = await this.client.SendAsync<TaskResponse[]>(HttpMethod.Get, "tasks", parameters?.ToQuery(), cancellationToken).ConfigureAwait(false);
            return tasks;
        }

        /// <inheritdoc/>
        public Task<TaskResponse> InspectTaskAsync(string id, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            return this.client.SendAsync<TaskResponse>(HttpMethod.Get, $"tasks/{Uri.EscapeDataString(id)}", cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ContainerLogFrame> GetTaskLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            ArgumentNullException.ThrowIfNull(parameters);
            return this.client.SendMultiplexedStreamAsync(HttpMethod.Get, $"tasks/{Uri.EscapeDataString(id)}/logs", parameters.ToQuery(), null, cancellationToken);
        }
    }
}
