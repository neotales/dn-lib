namespace Neotales.Docker
{

    /// <summary>Provides lossless Docker inspection for a named Engine resource.</summary>
    public interface IInspectOperations
    {
        /// <summary>Inspects a Docker resource and preserves its daemon response as JSON.</summary>
        /// <param name="id">The resource identifier, as the Engine returned it or as the caller
        ///     wrote it.</param>
        /// <param name="objectType">The kind of object, which is the sub-command of the
        ///     information command.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<DockerInspectResponse> InspectAsync(
            string id,
            DockerInspectObjectType objectType,
            DockerInspectParameters? parameters = null,
            CancellationToken cancellationToken = default);
    }
}
