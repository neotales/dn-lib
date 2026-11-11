using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Neotales.Docker
{

    /// <summary>RFC 6455 binary-message adapter over Docker's transport-neutral duplex stream.</summary>
    internal sealed class DockerWebSocketStream : Stream
    {
        private readonly Stream stream;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerWebSocketStream"/> class.
        /// <para>
        /// Reads and writes the Engine's WebSocket frames over one duplex stream.
        /// </para>
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        internal DockerWebSocketStream(Stream stream)
        {
            this.stream = stream;
        }

        private byte[] payload = [];

        private int offset;

        private bool fragmentedMessage;

        private bool closed;

        /// <inheritdoc/>
        public override bool CanRead
            => this.stream.CanRead;

        /// <inheritdoc/>
        public override bool CanSeek
            => false;

        /// <inheritdoc/>
        public override bool CanWrite
            => this.stream.CanWrite;

        /// <inheritdoc/>
        public override long Length
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override void Flush()
            => throw new NotSupportedException("Use FlushAsync.");

        /// <inheritdoc/>
        public override Task FlushAsync(CancellationToken cancellationToken)
            => this.stream.FlushAsync(cancellationToken);

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
            => throw new NotSupportedException("Use ReadAsync.");

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException("Use WriteAsync.");

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.IsEmpty)
                return 0;
            if (this.closed)
                return 0;
            while (this.offset == this.payload.Length)
            {
                var frame = await this.ReadFrameAsync(cancellationToken).ConfigureAwait(false);
                if (frame.opcode == 0x8)
                {
                    this.closed = true;
                    try
                    {
                        await this.WriteFrameAsync(0x8, frame.payload, cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException)
                    {
                        // Docker may close its half of the upgraded connection immediately after close.
                    }

                    return 0;
                }

                if (frame.opcode == 0x9)
                {
                    await this.WriteFrameAsync(0xA, frame.payload, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (frame.opcode == 0xA)
                    continue;
                if (frame.opcode is not (0x0 or 0x2))
                    throw new DockerConfigurationException($"Docker Engine sent unsupported WebSocket opcode {frame.opcode}.");
                if (frame.opcode == 0x0 && !this.fragmentedMessage)
                    throw new DockerConfigurationException("Docker Engine sent an unexpected WebSocket continuation frame.");
                if (frame.opcode == 0x2 && this.fragmentedMessage)
                    throw new DockerConfigurationException("Docker Engine started a WebSocket message before completing the previous message.");
                this.fragmentedMessage = !frame.fin;
                this.payload = frame.payload;
                this.offset = 0;
            }

            var count = Math.Min(buffer.Length, this.payload.Length - this.offset);
            this.payload.AsMemory(this.offset, count).CopyTo(buffer);
            this.offset += count;
            return count;
        }

        /// <inheritdoc/>
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (this.closed)
                throw new IOException("Cannot write to a closed Docker WebSocket attachment.");
            await this.WriteFrameAsync(0x2, buffer, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override async ValueTask DisposeAsync()
        {
            // base first: Stream.DisposeAsync is what marks the base's own state
            // released, and an override that skips it leaves a stream that
            // reports itself usable after it has been handed back.
            await base.DisposeAsync().ConfigureAwait(false);
            await this.stream.DisposeAsync().ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                this.stream.Dispose();
            base.Dispose(disposing);
        }

        private async ValueTask<(
            bool fin,
            byte opcode,
            byte[] payload)> ReadFrameAsync(CancellationToken cancellationToken)
        {
            var header = new byte[2];
            await this.stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            var fin = (header[0] & 0x80) != 0;
            var opcode = (byte)(header[0] & 0x0F);
            if ((header[0] & 0x70) != 0 || (header[1] & 0x80) != 0)
                throw new DockerConfigurationException("Docker Engine sent an invalid WebSocket frame.");
            var length = (ulong)(header[1] & 0x7F);
            if (length == 126)
            {
                var extended = new byte[2];
                await this.stream.ReadExactlyAsync(extended, cancellationToken).ConfigureAwait(false);
                length = BinaryPrimitives.ReadUInt16BigEndian(extended);
            }
            else if (length == 127)
            {
                var extended = new byte[8];
                await this.stream.ReadExactlyAsync(extended, cancellationToken).ConfigureAwait(false);
                length = BinaryPrimitives.ReadUInt64BigEndian(extended);
            }

            if (length > int.MaxValue)
                throw new DockerConfigurationException("Docker Engine sent an oversized WebSocket frame.");
            if (opcode >= 0x8 && (!fin || length > 125))
                throw new DockerConfigurationException("Docker Engine sent an invalid WebSocket control frame.");
            var framePayload = new byte[(int)length];
            await this.stream.ReadExactlyAsync(framePayload, cancellationToken).ConfigureAwait(false);
            return (fin, opcode, framePayload);
        }

        private async ValueTask WriteFrameAsync(byte opcode, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            var length = data.Length;
            var headerLength = length < 126 ? 6 : length <= ushort.MaxValue ? 8 : 14;
            var header = new byte[headerLength];
            header[0] = (byte)(0x80 | opcode);
            if (length < 126)
            {
                header[1] = (byte)(0x80 | length);
            }
            else if (length <= ushort.MaxValue)
            {
                header[1] = 0xFE;
                BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), (ushort)length);
            }
            else
            {
                header[1] = 0xFF;
                BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(2), (ulong)length);
            }

            var mask = header.AsSpan(headerLength - 4);
            RandomNumberGenerator.Fill(mask);
            var masked = data.ToArray();
            for (var index = 0; index < masked.Length; index++)
                masked[index] ^= mask[index % 4];
            await this.stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await this.stream.WriteAsync(masked, cancellationToken).ConfigureAwait(false);
        }
    }
}
