namespace Neotales.Docker
{

    /// <summary>Provides operations relating to Docker Swarm configs.</summary>
    public interface IConfigOperations
    {
        /// <summary>Gets Docker Swarm configs.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<ConfigResponse>> ListConfigsAsync(ConfigListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Gets a Docker Swarm config.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ConfigResponse> InspectConfigAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Creates a Docker Swarm config.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ConfigCreateResponse> CreateConfigAsync(ConfigCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Updates a Docker Swarm config at an expected version.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task UpdateConfigAsync(
            string id,
            long version,
            ConfigCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Removes a Docker Swarm config.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveConfigAsync(string id, CancellationToken cancellationToken = default);
    }
}
