namespace Neotales.Ssh
{

    /// <summary>
    /// Opens the stream for an expanded ProxyCommand. The library does not spawn a process.
    /// </summary>
    public interface ISshProxyCommandTransport
    {
        /// <summary>Opens a bidirectional stream for the expanded command.</summary>
        /// <param name="command">The command line to run, with its percent tokens already expanded.</param>
        /// <param name="cancellationToken">Cancels the attempt to start the command.</param>
        /// <returns>The stream connected to the peer.</returns>
        ValueTask<Stream> OpenAsync(string command, CancellationToken cancellationToken = default);
    }
}
