using System.Net;

namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class DockerStreamContent : HttpContent
    {
        private readonly Stream stream;

        /// <summary>
        /// Initializes a new instance of the <see cref="DockerStreamContent"/> class.
        /// <para>
        /// Sends a caller-owned stream as a request body without buffering it in memory first.
        /// </para>
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        /// <param name="mediaType">The media type the body is sent as, or null to let the
        ///     handler choose.</param>
        public DockerStreamContent(Stream stream, string? mediaType = null)
        {
            this.stream = stream;
            if (mediaType is not null)
                this.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
        }

        /// <inheritdoc/>
        protected override Task SerializeToStreamAsync(Stream target, TransportContext? context)
        {
            return this.stream.CopyToAsync(target);
        }

        /// <inheritdoc/>
        protected override Task SerializeToStreamAsync(Stream target, TransportContext? context, CancellationToken cancellationToken)
        {
            return this.stream.CopyToAsync(target, cancellationToken);
        }

        /// <inheritdoc/>
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
