namespace Neotales.Ssh
{
    /// <summary>The byte pipe for one accepted SSH shell. It is not a process.</summary>
    public sealed class SshShellSession
    {
        private readonly Func<CancellationToken, Task<byte[]?>> read;
        private readonly Func<ReadOnlyMemory<byte>, CancellationToken, Task> write;
        private SshTerminalOptions? terminal;

        /// <summary>Gets the PTY recorded from pty-req, including later window-change updates.</summary>
        /// <remarks>Null until the client requests a PTY. A read returns the latest size, not a frozen copy.</remarks>
        public SshTerminalOptions? Terminal => this.terminal;

        /// <summary>Reads the next bytes the client sent on the shell channel.</summary>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>The next chunk, or null when the client sends EOF or closes.</returns>
        public Task<byte[]?> ReadAsync(CancellationToken cancellationToken = default)
        {
            return this.read(cancellationToken);
        }

        /// <summary>Writes bytes to the client. They are not executed on this machine.</summary>
        /// <param name="data">The bytes to send as channel data.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>A task that completes after the bytes are written.</returns>
        public Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
        {
            return this.write(data, cancellationToken);
        }

        /// <summary>Initializes a new instance of the <see cref="SshShellSession"/> class.</summary>
        /// <param name="server">The channel that owns the transport.</param>
        internal SshShellSession(SshShellServer server)
            : this(server.ReadAsync, server.WriteDataAsync)
        {
        }

        /// <summary>Initializes a new instance of the <see cref="SshShellSession"/> class.</summary>
        /// <param name="channel">The windowed channel both directions share.</param>
        internal SshShellSession(SshChannelMux channel)
            : this(channel.ReadAsync, channel.WriteAsync)
        {
        }

        private SshShellSession(
            Func<CancellationToken, Task<byte[]?>> read,
            Func<ReadOnlyMemory<byte>, CancellationToken, Task> write)
        {
            this.read = read;
            this.write = write;
        }

        /// <summary>Replaces the recorded terminal after pty-req or window-change.</summary>
        /// <param name="value">The terminal to expose to the callback.</param>
        internal void ReplaceTerminal(SshTerminalOptions value)
        {
            this.terminal = value;
        }
    }
}
