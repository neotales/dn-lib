namespace Neotales.Docker
{

    /// <summary>Provides Docker Engine h2c session operations.</summary>
    public interface ISessionOperations
    {
        /// <summary>Opens a duplex h2c session for server callback services.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <remarks>The caller owns and must dispose the returned stream. The stream begins after Docker's successful HTTP 101 upgrade.</remarks>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<Stream> OpenSessionAsync(CancellationToken cancellationToken = default);
    }
}
