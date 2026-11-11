namespace Neotales.Docker
{

    /// <summary>Contains bytes read from an attached Docker stream.</summary>
    public readonly record struct DockerStreamReadResult(ContainerLogSource Stream, int Count)
    {
        /// <summary>Gets a value indicating whether the attachment reached end of stream.</summary>
        public bool IsEndOfStream
            => this.Count == 0;
    }

    /// <summary>Represents a duplex Docker attach or exec stream.</summary>
    public sealed class DockerAttachment : IDisposable, IAsyncDisposable
    {
        private readonly Stream stream;

        private readonly bool multiplexed;

        private readonly byte[] header = new byte[8];

        private ContainerLogSource currentStream;

        private int remaining;

        /// <summary>Initializes a new instance of the <see cref="DockerAttachment"/> class.Creates a duplex attachment over a caller-provided stream.</summary>
        /// <param name="stream">The owned duplex stream.</param>
        /// <param name="multiplexed">Whether Docker frame headers prefix output.</param>
        public DockerAttachment(Stream stream, bool multiplexed)
        {
            ArgumentNullException.ThrowIfNull(stream);
            this.stream = stream;
            this.multiplexed = multiplexed;
        }

        /// <summary>Gets a value indicating whether Docker prefixes output with multiplexed frame headers.</summary>
        public bool IsMultiplexed
            => this.multiplexed;

        /// <summary>Writes bytes to the attached process standard input.</summary>
        /// <param name="buffer">The caller-owned receive buffer.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A task that completes when the bytes have been written.</returns>
        public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => this.stream.WriteAsync(buffer, cancellationToken);

        /// <summary>Flushes bytes written to the attached process standard input.</summary>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        public Task FlushAsync(CancellationToken cancellationToken = default)
            => this.stream.FlushAsync(cancellationToken);

        /// <summary>Reads the next output bytes and identifies their Docker stream.</summary>
        /// <param name="buffer">The caller-owned receive buffer.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The bytes read and the stream they came from.</returns>
        public async ValueTask<DockerStreamReadResult> ReadOutputAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.IsEmpty)
                return new DockerStreamReadResult(ContainerLogSource.StandardOutput, 0);

            if (!this.multiplexed)
                return new DockerStreamReadResult(ContainerLogSource.StandardOutput, await this.stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

            while (this.remaining == 0)
            {
                if (!await DockerClient.ReadExactAsync(this.stream, this.header, allowEndOfStream: true, cancellationToken).ConfigureAwait(false))
                    return new DockerStreamReadResult(ContainerLogSource.StandardOutput, 0);

                if (this.header[0] is > 2 || this.header[4] > 127)
                    throw new DockerConfigurationException("Docker API returned an invalid multiplexed stream frame.");

                this.currentStream = (ContainerLogSource)this.header[0];
                this.remaining = (this.header[4] << 24) | (this.header[5] << 16) | (this.header[6] << 8) | this.header[7];
            }

            var read = await this.stream.ReadAsync(buffer[..Math.Min(buffer.Length, this.remaining)], cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new DockerConfigurationException("Docker API ended an attached stream before completing a frame.");

            this.remaining -= read;
            return new DockerStreamReadResult(this.currentStream, read);
        }

        /// <inheritdoc />
        public void Dispose()
            => this.stream.Dispose();

        /// <inheritdoc />
        public ValueTask DisposeAsync()
            => this.stream.DisposeAsync();
    }
}
