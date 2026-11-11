namespace Neotales.Docker
{

    /// <summary>
    /// Identifies the source stream of a multiplexed container log frame.
    /// </summary>
    public enum ContainerLogSource
    {
        /// <summary>Standard input.</summary>
        StandardInput,

        /// <summary>Standard output.</summary>
        StandardOutput,

        /// <summary>Standard error.</summary>
        StandardError,
    }

    /// <summary>
    /// Contains a single Docker multiplexed container log frame.
    /// </summary>
    /// <remarks>
    /// The frame and payload returned by a streaming operation are reused when
    /// the enumerator advances. Copy the payload before advancing if it must be
    /// retained.
    /// </remarks>
    public sealed class ContainerLogFrame
    {
        private ContainerLogSource stream;
        private ReadOnlyMemory<byte> payload;

        /// <summary>Gets the source stream.</summary>
        public ContainerLogSource Stream
        {
            get => this.stream;
            init => this.stream = value;
        }

        /// <summary>Gets the frame payload.</summary>
        public ReadOnlyMemory<byte> Payload
        {
            get => this.payload;
            init => this.payload = value;
        }

        /// <summary>
        /// Points this frame at the next stream and payload, so one frame can be reused per read.
        /// </summary>
        /// <param name="stream">The stream to read from or write to. The caller keeps ownership
        ///     of it.</param>
        /// <param name="payload">One message payload, which is the part of a frame that is not
        ///     its header.</param>
        internal void Reset(ContainerLogSource stream, ReadOnlyMemory<byte> payload)
        {
            this.stream = stream;
            this.payload = payload;
        }
    }
}
