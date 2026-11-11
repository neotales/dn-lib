namespace Neotales.Docker
{

    /// <summary>Provides operations relating to image distribution metadata.</summary>
    public interface IDistributionOperations
    {
        /// <summary>Gets registry distribution metadata for an image.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<DistributionInspectResponse> InspectImageAsync(string name, CancellationToken cancellationToken = default);
    }
}
