using System.Threading.Channels;

namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Moves bytes between the session loop and the HTTP/2 connection. The loop
    /// writes the request direction and reads the response direction while the
    /// transport does the opposite.
    /// </summary>
    internal sealed class SessionPipe : Stream
    {
        private readonly Direction inbound = new();

        private readonly Direction outbound = new();

        /// <summary>Gets the stream length, which is unknown.</summary>
        public override long Length => throw new NotSupportedException();

        /// <summary>Gets or sets the stream position, which is not seekable.</summary>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>Gets a value indicating whether the stream can be read.</summary>
        public override bool CanRead => true;

        /// <summary>Gets a value indicating whether the stream can seek.</summary>
        public override bool CanSeek => false;

        /// <summary>Gets a value indicating whether the stream can be written.</summary>
        public override bool CanWrite => true;

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override Task FlushAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
            => this.Read(buffer.AsSpan(offset, count));

        /// <inheritdoc />
        public override int Read(Span<byte> buffer)
            => this.inbound.Read(buffer);

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
            => this.inbound.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc />
        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken)
        {
            return await this.inbound.ReadAsync(buffer.AsMemory(offset, count), cancellationToken)
                .ConfigureAwait(false);
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value)
            => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count)
            => this.Write(buffer.AsSpan(offset, count));

        /// <inheritdoc />
        public override void Write(ReadOnlySpan<byte> buffer)
            => this.outbound.Push(buffer);

        /// <inheritdoc />
        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            this.outbound.Push(buffer.Span);
            return ValueTask.CompletedTask;
        }

        /// <summary>Queues bytes for the reader.</summary>
        /// <param name="bytes">The bytes to queue. The caller may reuse the buffer.</param>
        internal void Push(ReadOnlySpan<byte> bytes)
            => this.inbound.Push(bytes);

        /// <summary>Runs after the reader has consumed a whole buffer.</summary>
        /// <param name="callback">The callback that receives the byte count.</param>
        internal void OnDrained(Action<int> callback)
            => this.inbound.Drained = callback;

        /// <summary>Takes bytes the other side wrote.</summary>
        /// <param name="buffer">The buffer to fill.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>The number of bytes read, or zero at the end of the stream.</returns>
        internal ValueTask<int> TakeAsync(Memory<byte> buffer, CancellationToken cancellationToken)
            => this.outbound.ReadAsync(buffer, cancellationToken);

        /// <summary>Ends both directions.</summary>
        /// <param name="failure">The failure to report, or null for a clean end.</param>
        internal void Complete(Exception? failure)
        {
            this.inbound.Complete(failure);
            this.outbound.Complete(failure);
        }

        /// <summary>
        /// Ends only the direction the other side reads, which is what a half-close
        /// means. The reader keeps receiving what this side writes until the pipe is
        /// completed or disposed.
        /// </summary>
        /// <param name="failure">The failure to report, or null for a clean end.</param>
        internal void CompleteWrite(Exception? failure)
            => this.outbound.Complete(failure);

        private sealed class Direction
        {
            private readonly Channel<byte[]> channel = Channel.CreateUnbounded<byte[]>(
                new UnboundedChannelOptions
                {
                    SingleReader = true,
                    SingleWriter = true,
                });

            private byte[]? head;

            private int offset;

            internal Action<int>? Drained
            {
                get; set;
            }

            internal void Push(ReadOnlySpan<byte> bytes)
            {
                if (bytes.IsEmpty)
                    return;

                this.channel.Writer.TryWrite(bytes.ToArray());
            }

            internal void Complete(Exception? failure)
                => this.channel.Writer.TryComplete(failure);

            internal int Read(Span<byte> buffer)
            {
                var available = this.Available;
                if (available == 0)
                    return 0;

                var read = Math.Min(available, buffer.Length);
                this.head!.AsSpan(this.offset, read).CopyTo(buffer);
                this.offset += read;
                this.Drain();
                return read;
            }

            internal async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
            {
                while (true)
                {
                    if (this.Available > 0)
                        return this.Read(buffer.Span);

                    byte[] next;
                    try
                    {
                        next = await this.channel.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (ChannelClosedException exception)
                    {
                        if (exception.InnerException is not null)
                            throw exception.InnerException;

                        return 0;
                    }

                    this.head = next;
                    this.offset = 0;
                }
            }

            private int Available
            {
                get
                {
                    if (this.head is null)
                        return 0;

                    return this.head.Length - this.offset;
                }
            }

            private void Drain()
            {
                if (this.offset < this.head!.Length)
                    return;

                var drained = this.head.Length;
                this.head = null;
                this.offset = 0;
                this.Drained?.Invoke(drained);
            }
        }
    }
}
