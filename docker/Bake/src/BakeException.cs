namespace Neotales.Docker.Bake
{

    /// <summary>A Bake document cannot be parsed or planned.</summary>
    public sealed class BakeException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="BakeException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        public BakeException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="BakeException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="innerException">The cause.</param>
        public BakeException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
