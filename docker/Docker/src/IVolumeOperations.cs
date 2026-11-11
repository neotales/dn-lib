namespace Neotales.Docker
{

    /// <summary>
    /// Provides operations relating to Docker volumes.
    /// </summary>
    public interface IVolumeOperations
    {
        /// <summary>Gets volumes known to the Docker Engine.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<VolumeListResponse> ListVolumesAsync(VolumeListParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Creates a volume.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<VolumeResponse> CreateVolumeAsync(VolumeCreateParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Gets detailed information about a volume.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<VolumeResponse> InspectVolumeAsync(string name, CancellationToken cancellationToken = default);

        /// <summary>Removes a volume.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="force">Whether to act even when the Engine would refuse. A null value
        ///     leaves the decision to the Engine.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task RemoveVolumeAsync(string name, bool? force = null, CancellationToken cancellationToken = default);

        /// <summary>Removes unused volumes.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<VolumePruneResponse> PruneVolumesAsync(VolumePruneParameters? parameters = null, CancellationToken cancellationToken = default);
    }
}
