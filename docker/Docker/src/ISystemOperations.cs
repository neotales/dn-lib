namespace Neotales.Docker
{

    /// <summary>
    /// Provides operations for Docker Engine system endpoints.
    /// </summary>
    public interface ISystemOperations
    {
        /// <summary>
        /// Checks whether the Docker Engine is reachable.
        /// </summary>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>A task that completes when the Engine responds successfully.</returns>
        Task PingAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets Docker Engine version information.
        /// </summary>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The Docker Engine version information.</returns>
        Task<DockerVersionResponse> GetVersionAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets Docker Engine system information.
        /// </summary>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The Docker Engine system information.</returns>
        Task<DockerSystemInfoResponse> GetSystemInfoAsync(CancellationToken cancellationToken = default);

        /// <summary>Streams Docker daemon events.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One event per read, until the caller stops or the request ends.</returns>
        IAsyncEnumerable<DockerEventResponse> GetEventsAsync(DockerEventsParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Gets Docker Engine disk-usage information.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<DockerDiskUsageResponse> GetDiskUsageAsync(CancellationToken cancellationToken = default);

        /// <summary>Authenticates the supplied registry credentials with Docker Engine.</summary>
        /// <param name="authentication">The registry authentication the request carries.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<RegistryAuthenticationResponse> AuthenticateRegistryAsync(RegistryAuthentication authentication, CancellationToken cancellationToken = default);

        /// <summary>Removes unused Docker build-cache entries.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<BuilderPruneResponse> PruneBuildCacheAsync(BuilderPruneParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Removes unused Docker containers, networks, images, and daemon-managed cache resources.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SystemPruneResponse> PruneSystemAsync(SystemPruneParameters? parameters = null, CancellationToken cancellationToken = default);
    }
}
