namespace Neotales.Docker
{

    /// <summary>
    /// Represents an invalid Docker client configuration.
    /// </summary>
    public sealed class DockerConfigurationException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DockerConfigurationException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        public DockerConfigurationException(string message)
            : base(message)
        {
        }
    }
}
