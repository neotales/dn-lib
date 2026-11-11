namespace Neotales.Docker
{

    /// <summary>
    /// Provides operations relating to Docker networks.
    /// </summary>
    public interface INetworkOperations
    {
        /// <summary>Gets networks known to the Docker Engine.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<NetworkResponse>> ListNetworksAsync(NetworkListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Gets detailed information about a network.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<NetworkResponse> InspectNetworkAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Creates a network.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<NetworkCreateResponse> CreateNetworkAsync(NetworkCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Removes a network.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveNetworkAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Connects a container to a network.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task ConnectNetworkAsync(string id, NetworkConnectParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Disconnects a container from a network.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task DisconnectNetworkAsync(
            string id,
            NetworkDisconnectParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Removes unused networks.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<NetworkPruneResponse> PruneNetworksAsync(NetworkPruneParameters? parameters = null, CancellationToken cancellationToken = default);
    }
}
