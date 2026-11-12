using System.Text;

namespace Neotales.Docker.Cli.Console
{
    /// <summary>
    /// Adapts a text writer to a UTF-8 byte stream without buffering the full response.
    /// </summary>
    internal sealed class TextWriterStream : Stream
    {
        private const int CharacterBufferSize = 4096;

        private readonly TextWriter writer;
        private readonly Decoder decoder;
        private readonly char[] characters = new char[CharacterBufferSize];
        private readonly CancellationToken cancellationToken;
        private bool disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="TextWriterStream"/> class.
        /// </summary>
        /// <param name="writer">The destination text writer.</param>
        /// <param name="cancellationToken">A token that cancels writes.</param>
        internal TextWriterStream(
            TextWriter writer,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(writer);
            this.writer = writer;
            this.decoder = Encoding.UTF8.GetDecoder();
            this.cancellationToken = cancellationToken;
        }

        /// <inheritdoc/>
        public override bool CanRead
            => false;

        /// <inheritdoc/>
        public override bool CanSeek
            => false;

        /// <inheritdoc/>
        public override bool CanWrite
            => true;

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
        {
            this.EnsureNotDisposed();
            this.cancellationToken.ThrowIfCancellationRequested();
            this.WriteDecoded(ReadOnlySpan<byte>.Empty, flush: true);
            this.writer.Flush();
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value)
            => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(offset + count, buffer.Length);
            this.Write(buffer.AsSpan(offset, count));
        }

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            this.EnsureNotDisposed();
            this.cancellationToken.ThrowIfCancellationRequested();
            this.WriteDecoded(buffer, flush: false);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing && !this.disposed)
            {
                this.WriteDecoded(ReadOnlySpan<byte>.Empty, flush: true);
                this.writer.Flush();
                this.disposed = true;
            }

            base.Dispose(disposing);
        }

        private void EnsureNotDisposed()
        {
            ObjectDisposedException.ThrowIf(
                this.disposed,
                typeof(TextWriterStream));
        }

        private void WriteDecoded(ReadOnlySpan<byte> buffer, bool flush)
        {
            while (!buffer.IsEmpty)
            {
                this.cancellationToken.ThrowIfCancellationRequested();
                int input = Math.Min(buffer.Length, CharacterBufferSize / 2);
                int written = this.decoder.GetChars(
                    buffer[..input],
                    this.characters,
                    flush: false);
                if (written > 0)
                    this.writer.Write(this.characters.AsSpan(0, written));

                buffer = buffer[input..];
            }

            if (!flush)
                return;

            this.cancellationToken.ThrowIfCancellationRequested();
            int final = this.decoder.GetChars(
                ReadOnlySpan<byte>.Empty,
                this.characters,
                flush: true);
            if (final > 0)
                this.writer.Write(this.characters.AsSpan(0, final));
        }
    }
}
