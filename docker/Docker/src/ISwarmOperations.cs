namespace Neotales.Docker
{

    /// <summary>Provides Docker Swarm management operations.</summary>
    public interface ISwarmOperations
    {
        /// <summary>Gets the Swarm unlock key.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmUnlockResponse> GetUnlockKeyAsync(CancellationToken cancellationToken = default);

        /// <summary>Initializes a new Swarm and returns the manager node ID.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<string> InitializeAsync(SwarmInitializeParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Gets the active Swarm configuration.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmInspectResponse> InspectAsync(CancellationToken cancellationToken = default);

        /// <summary>Joins the local engine to a Swarm.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task JoinAsync(SwarmJoinParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Leaves the active Swarm.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task LeaveAsync(SwarmLeaveParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Unlocks an encrypted Swarm manager.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task UnlockAsync(SwarmUnlockParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Updates the active Swarm at an expected version.</summary>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task UpdateAsync(long version, SwarmUpdateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Creates a Swarm service.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmServiceCreateResponse> CreateServiceAsync(SwarmServiceCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Gets a Swarm service.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmServiceResponse> InspectServiceAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Gets Swarm services.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<SwarmServiceResponse>> ListServicesAsync(SwarmServiceListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Updates a Swarm service at an expected version.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmServiceUpdateResponse> UpdateServiceAsync(
            string id,
            long version,
            SwarmServiceCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Rolls a Swarm service back to its previous specification.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmServiceUpdateResponse> RollbackServiceAsync(
            string id,
            long version,
            SwarmServiceCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Removes a Swarm service.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveServiceAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Streams multiplexed service log frames.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One log frame per read, until the caller stops or the service does.</returns>
        IAsyncEnumerable<ContainerLogFrame> GetServiceLogsAsync(string id, ContainerLogsParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Gets Swarm nodes.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<SwarmNodeResponse>> ListNodesAsync(CancellationToken cancellationToken = default);

        /// <summary>Gets a Swarm node.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SwarmNodeResponse> InspectNodeAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Updates a Swarm node at an expected version.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task UpdateNodeAsync(
            string id,
            long version,
            SwarmNodeUpdateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Removes a Swarm node.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="force">Whether to act even when the Engine would refuse. A null value
        ///     leaves the decision to the Engine.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveNodeAsync(string id, bool? force = null, CancellationToken cancellationToken = default);
    }
}
