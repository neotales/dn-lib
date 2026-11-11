namespace Neotales.Ssh
{

    /// <summary>Thrown when captured SSH output exceeds a configured limit.</summary>
    public sealed class SshOutputLimitExceededException : InvalidOperationException
    {
        /// <summary>Initializes a new instance of the <see cref="SshOutputLimitExceededException"/> class.</summary>
        /// <param name="output">The output limit that was exceeded.</param>
        /// <param name="maximumBytes">The configured maximum number of bytes.</param>
        public SshOutputLimitExceededException(string output, int maximumBytes)
            : base($"SSH {output} capture exceeded its {maximumBytes}-byte limit.")
        {
            this.Output = output;
            this.MaximumBytes = maximumBytes;
        }

        /// <summary>Gets the output limit that was exceeded.</summary>
        public string Output
        {
            get;
        }

        /// <summary>Gets the configured maximum number of bytes.</summary>
        public int MaximumBytes
        {
            get;
        }
    }
}
