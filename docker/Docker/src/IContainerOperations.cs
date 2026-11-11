namespace Neotales.Docker
{

    /// <summary>
    /// Provides operations relating to Docker containers.
    /// </summary>
    public interface IContainerOperations
    {
        /// <summary>
        /// Gets detailed information about a container.
        /// </summary>
        /// <param name="id">The ID or name of the container.</param>
        /// <param name="parameters">The inspection options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The container inspection response.</returns>
        Task<ContainerInspectResponse> InspectContainerAsync(
            string id,
            ContainerInspectParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Removes a container.
        /// </summary>
        /// <param name="id">The ID or name of the container.</param>
        /// <param name="parameters">The remove options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>A task that completes when the container is removed.</returns>
        Task RemoveContainerAsync(string id, ContainerRemoveParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Starts a container.
        /// </summary>
        /// <param name="id">The ID or name of the container.</param>
        /// <param name="parameters">The start options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns><see langword="true"/> when the container was started; otherwise <see langword="false"/> when it was already running.</returns>
        Task<bool> StartContainerAsync(
            string id,
            ContainerStartParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Stops a container.
        /// </summary>
        /// <param name="id">The ID or name of the container.</param>
        /// <param name="parameters">The stop options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns><see langword="true"/> when the container was stopped; otherwise <see langword="false"/> when it was already stopped.</returns>
        Task<bool> StopContainerAsync(string id, ContainerStopParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Creates a container from an image.
        /// </summary>
        /// <param name="parameters">The container configuration.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The created container information.</returns>
        Task<CreateContainerResponse> CreateContainerAsync(CreateContainerParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets containers known to the Docker Engine.
        /// </summary>
        /// <param name="parameters">The list options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The matching containers.</returns>
        Task<IList<ContainerListResponse>> ListContainersAsync(ContainersListParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Streams multiplexed standard output and standard error frames from a container.
        /// </summary>
        /// <param name="id">The ID or name of the container.</param>
        /// <param name="parameters">The log options.</param>
        /// <param name="cancellationToken">A token that cancels the request and response stream.</param>
        /// <returns>The multiplexed log frames.</returns>
        IAsyncEnumerable<ContainerLogFrame> GetLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Attaches a duplex stream to a running container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<DockerAttachment> AttachContainerAsync(string id, ContainerAttachParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Gets a tar archive and path metadata from a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ContainerArchiveResponse> GetArchiveAsync(
            string id,
            ContainerArchiveParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Exports a container filesystem as a tar stream. The caller owns and must dispose the returned stream.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<Stream> ExportContainerAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Creates a checkpoint for a container on daemons that support CRIU checkpointing.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task CreateCheckpointAsync(
            string id,
            ContainerCheckpointCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Gets the checkpoints known for a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<ContainerCheckpointResponse>> ListCheckpointsAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Removes a container checkpoint.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="checkpointId">The checkpoint the caller named.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveCheckpointAsync(string id, string checkpointId, CancellationToken cancellationToken = default);

        /// <summary>Gets path metadata without downloading its archive.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ContainerPathStatResponse> InspectArchiveAsync(
            string id,
            ContainerArchiveParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Extracts a tar archive into a container without taking ownership of the source stream.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="archive">The archive bytes to send.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task ExtractArchiveAsync(
            string id,
            ContainerArchiveExtractParameters parameters,
            Stream archive,
            CancellationToken cancellationToken = default);

        /// <summary>Pauses a running container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<bool> PauseContainerAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Unpauses a paused container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<bool> UnpauseContainerAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Restarts a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<bool> RestartContainerAsync(
            string id,
            ContainerRestartParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Sends a signal to a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task KillContainerAsync(
            string id,
            ContainerKillParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Renames a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RenameContainerAsync(string id, string name, CancellationToken cancellationToken = default);

        /// <summary>Waits for a container to reach the requested condition.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ContainerWaitResponse> WaitContainerAsync(
            string id,
            ContainerWaitParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Streams resource statistics for a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One sample per read, until the caller stops or the container does.</returns>
        IAsyncEnumerable<ContainerStatsResponse> GetStatsAsync(
            string id,
            ContainerStatsParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Gets processes running in a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ContainerProcessesResponse> ListProcessesAsync(
            string id,
            ContainerProcessesParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Gets filesystem changes made by a container.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<ContainerFileSystemChangeResponse>> GetChangesAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Updates a container's resource configuration.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ContainerUpdateResponse> UpdateContainerAsync(string id, ContainerUpdateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Resizes a container TTY.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task ResizeTtyAsync(string id, ContainerResizeParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Removes unused containers.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ContainerPruneResponse> PruneContainersAsync(ContainerPruneParameters? parameters = null, CancellationToken cancellationToken = default);
    }
}
