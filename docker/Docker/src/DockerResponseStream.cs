namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class DockerResponseStream : Stream
    {
        private readonly Stream stream;
        private readonly HttpRequestMessage request;
        private readonly HttpResponseMessage response;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerResponseStream"/> class.
        /// <para>
        /// Wraps a response body as a stream that also owns the response it came from.
        /// </para>
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        /// <param name="request">The request the sender is answering.</param>
        /// <param name="response">The daemon's response for the operation.</param>
        internal DockerResponseStream(
            Stream stream,
            HttpRequestMessage request,
            HttpResponseMessage response)
        {
            this.stream = stream;
            this.request = request;
            this.response = response;
        }

        /// <inheritdoc/>
        public override bool CanRead
            => this.stream.CanRead;

        /// <inheritdoc/>
        public override bool CanSeek
            => false;

        /// <inheritdoc/>
        public override bool CanWrite
            => false;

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
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override Task FlushAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
            => this.stream.Read(buffer, offset, count);

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer)
            => this.stream.Read(buffer);

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => this.stream.ReadAsync(buffer, offset, count, cancellationToken);

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => this.stream.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override async ValueTask DisposeAsync()
        {
            // base first: Stream.DisposeAsync is what marks the base's own state
            // released, and an override that skips it leaves a stream that
            // reports itself usable after it has been handed back.
            await base.DisposeAsync().ConfigureAwait(false);
            await this.stream.DisposeAsync().ConfigureAwait(false);
            this.response.Dispose();
            this.request.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                this.stream.Dispose();
                this.response.Dispose();
                this.request.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
