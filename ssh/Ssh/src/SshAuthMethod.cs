namespace Neotales.Ssh
{

    /// <summary>
    /// Defines supported SSH authentication methods.
    /// </summary>
    /// <remarks>
    /// <example>
    /// <code lang="csharp">
    /// var method = SshAuthMethod.Password;
    /// Console.WriteLine(method);
    /// </code>
    /// </example>
    /// </remarks>
    public enum SshAuthMethod
    {
        /// <summary>
        /// Password-based authentication.
        /// </summary>
        Password,

        /// <summary>
        /// Public-key authentication using an identity key.
        /// </summary>
        PublicKey,

        /// <summary>
        /// Keyboard-interactive authentication using caller-provided prompt responses.
        /// </summary>
        KeyboardInteractive,

        /// <summary>
        /// GSSAPI authentication using an application-provided policy.
        /// </summary>
        GssApi,

        /// <summary>
        /// Hostbased authentication using an explicit client host key.
        /// It is not public-key authentication.
        /// </summary>
        Hostbased,

        /// <summary>
        /// The RFC 4252 <c>none</c> probe. It is not a method to continue after
        /// the server answers the probe.
        /// </summary>
        None,
    }
}
