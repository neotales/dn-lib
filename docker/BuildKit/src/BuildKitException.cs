namespace Neotales.Docker.BuildKit
{

    /// <summary>A BuildKit address cannot be used by this client.</summary>
    public sealed class BuildKitConfigurationException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitConfigurationException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        public BuildKitConfigurationException(string message)
            : base(message)
        {
        }
    }

    /// <summary>A BuildKit call failed.</summary>
    public sealed class BuildKitException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        public BuildKitException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="BuildKitException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="innerException">The cause.</param>
        public BuildKitException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
