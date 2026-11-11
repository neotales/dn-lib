namespace Neotales.Docker
{

    /// <summary>Provides operations relating to Docker Swarm secrets.</summary>
    public interface ISecretOperations
    {
        /// <summary>Gets Docker Swarm secrets.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<SecretResponse>> ListSecretsAsync(SecretListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Gets a Docker Swarm secret.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SecretResponse> InspectSecretAsync(string id, CancellationToken cancellationToken = default);

        /// <summary>Creates a Docker Swarm secret.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<SecretCreateResponse> CreateSecretAsync(SecretCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Updates a Docker Swarm secret at an expected version.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="version">The swarm object version. The Engine rejects a version older
        ///     than the one it holds.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task UpdateSecretAsync(
            string id,
            long version,
            SecretCreateParameters parameters,
            CancellationToken cancellationToken = default);

        /// <summary>Removes a Docker Swarm secret.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveSecretAsync(string id, CancellationToken cancellationToken = default);
    }
}
