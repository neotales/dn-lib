namespace Neotales.Ssh
{

    /// <summary>
    /// Identifies an expected operational SSH failure.
    /// </summary>
    public enum SshErrorCode
    {
        /// <summary>
        /// The failure could not be classified more precisely.
        /// </summary>
        Unknown,

        /// <summary>
        /// The operation was cancelled.
        /// </summary>
        Cancelled,

        /// <summary>
        /// The operation exceeded its configured timeout.
        /// </summary>
        TimedOut,

        /// <summary>
        /// A connection could not be established or maintained.
        /// </summary>
        Connection,

        /// <summary>
        /// Authentication was rejected or could not be completed.
        /// </summary>
        Authentication,

        /// <summary>
        /// Server host identity validation failed.
        /// </summary>
        HostKey,

        /// <summary>
        /// The peer sent an invalid or unsupported protocol message.
        /// </summary>
        Protocol,

        /// <summary>
        /// A remote command returned a non-zero exit status or signal.
        /// </summary>
        RemoteCommand,

        /// <summary>
        /// The peer rejected a requested environment variable.
        /// </summary>
        EnvironmentRejected,

        /// <summary>
        /// The requested SSH feature or algorithm is unsupported.
        /// </summary>
        Unsupported,

        /// <summary>
        /// SSH configuration could not be resolved.
        /// </summary>
        Configuration,
    }
}
