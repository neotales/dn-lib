namespace Neotales.Docker
{

    /// <summary>Provides operations relating to Docker exec instances.</summary>
    public interface IExecOperations
    {
        /// <summary>Creates an exec instance in a container.</summary>
        /// <param name="containerId">The container the frame came from.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ExecCreateResponse> CreateExecAsync(
            string containerId,
            ExecCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Gets detailed exec instance information.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ExecInspectResponse> InspectExecAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Starts an exec instance and streams multiplexed output.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One log frame per read, until the caller stops or the exec does.</returns>
        IAsyncEnumerable<ContainerLogFrame> StartExecAsync(
            string id,
            ExecStartParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Starts an exec instance with a duplex stream for standard input and output.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<DockerAttachment> StartExecInteractiveAsync(
            string id,
            ExecStartParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Resizes an exec instance's TTY.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task ResizeExecTtyAsync(string id, ContainerResizeParameters parameters, CancellationToken cancellationToken = default);
    }
}
