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

        /// <summary>Opens a caller-owned Engine BuildKit control connection after the h2c upgrade.</summary>
        /// <param name="cancellationToken">Cancels the connection.</param>
        /// <returns>The duplex control stream; the caller must dispose it.</returns>
        Task<Stream> OpenBuildKitAsync(CancellationToken cancellationToken = default);

        /// <summary>Opens a caller-owned callback session with BuildKit session metadata.</summary>
        /// <param name="id">The session identifier used by the solve.</param>
        /// <param name="methods">The callback method URLs to advertise.</param>
        /// <param name="cancellationToken">Cancels the connection.</param>
        /// <returns>The duplex callback stream; the caller must dispose it.</returns>
        Task<Stream> OpenBuildKitSessionAsync(string id, IReadOnlyList<string> methods, CancellationToken cancellationToken = default);
    }
}
