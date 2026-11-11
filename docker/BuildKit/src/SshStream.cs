namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// One <c>ForwardAgent</c> sub-call. The daemon dials the client and both
    /// directions are relayed as raw <c>BytesMessage</c> payloads, following
    /// upstream <c>sshforward.Copy</c>: a daemon half-close closes only the agent
    /// write side, and the agent-to-daemon direction drains until the agent closes.
    /// </summary>
    /// <remarks>
    /// The agent behind the relay is the host's own socket, relayed byte for byte
    /// rather than terminated here, so the key material never passes through this
    /// process.
    /// </remarks>
    internal sealed class SshStream : IAsyncDisposable
    {
        private readonly CancellationTokenSource lifetime = new();

        private BuildKitSshAgent? relay;

        private int disposed;

        /// <summary>Gets the connected agent.</summary>
        internal BuildKitSshAgent Agent
            => this.relay
                ?? throw new InvalidOperationException("The SSH agent is not connected.");

        /// <summary>Gets or sets a relay failure observed by the pump.</summary>
        internal Exception? Failure
        {
            get; set;
        }

        /// <summary>Gets the reader for daemon-to-agent messages.</summary>
        internal GrpcChunkReader Reader { get; } = new();

        /// <summary>Closes the agent and unblocks the pump.</summary>
        /// <returns>A task that completes when the connection is closed.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref this.disposed, 1) != 0)
                return;

            await this.lifetime.CancelAsync().ConfigureAwait(false);
            if (this.relay is not null)
                await this.relay.DisposeAsync().ConfigureAwait(false);

            this.lifetime.Dispose();
        }

        /// <summary>
        /// Connects the relay by dialing the agent socket the host runs.
        /// </summary>
        /// <param name="mount">The SSH mount the daemon asked for.</param>
        /// <returns>A task that completes when the agent is ready.</returns>
        internal async Task ConnectAsync(BuildKitSshMount mount)
        {
            ArgumentNullException.ThrowIfNull(mount);

            this.relay = await BuildKitSshAgent.DialAsync(
                mount.AgentPath,
                this.lifetime.Token).ConfigureAwait(false);
        }

        /// <summary>Closes the agent write side so the agent sees end of input.</summary>
        internal void CloseWrite()
            => this.Agent.CloseWrite();

        /// <summary>Reads agent output for the pump that forwards it to buildkitd.</summary>
        /// <param name="buffer">The caller-owned receive buffer.</param>
        /// <returns>The bytes read, or zero at end of stream.</returns>
        internal Task<int> ReadAsync(Memory<byte> buffer)
            => this.Agent.ReadAsync(buffer);

        /// <summary>Writes relayed daemon bytes into the agent.</summary>
        /// <param name="bytes">Bytes from a <c>BytesMessage</c>.</param>
        /// <returns>A task that completes when the agent accepted the bytes.</returns>
        internal Task WriteAsync(ReadOnlyMemory<byte> bytes)
            => this.Agent.WriteAsync(bytes);
    }
}
