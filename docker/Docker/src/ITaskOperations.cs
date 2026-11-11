namespace Neotales.Docker
{

    /// <summary>Provides operations relating to Docker Swarm tasks.</summary>
    public interface ITaskOperations
    {
        /// <summary>Gets Docker Swarm tasks.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<TaskResponse>> ListTasksAsync(TaskListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Gets a Docker Swarm task.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<TaskResponse> InspectTaskAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Streams multiplexed task log frames.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One log frame per read, until the caller stops or the task does.</returns>
        IAsyncEnumerable<ContainerLogFrame> GetTaskLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default);
    }
}
