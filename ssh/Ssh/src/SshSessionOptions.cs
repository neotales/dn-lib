namespace Neotales.Ssh
{

    /// <summary>
    /// Defines per-session options for managed SSH session setup.
    /// </summary>
    /// <remarks>
    /// <example>
    /// <code lang="csharp">
    /// var options = new SshSessionOptions(
    ///     env: new Dictionary&lt;string, string&gt; { ["APP_ENV"] = "override" },
    ///     strictEnv: true);
    /// </code>
    /// </example>
    /// </remarks>
    public sealed class SshSessionOptions
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SshSessionOptions"/> class.
        /// </summary>
        /// <param name="env">Per-session environment overrides.</param>
        /// <param name="strictEnv">A value indicating whether env rejection should fail this session.</param>
        /// <param name="terminal">Optional terminal settings for a future PTY or shell request.</param>
        /// <param name="maxStdoutBytes">Maximum stdout bytes retained by result collection.</param>
        /// <param name="maxStderrBytes">Maximum stderr bytes retained by result collection.</param>
        /// <param name="maxCombinedOutputBytes">Maximum total stdout and stderr bytes retained by result collection.</param>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var options = new SshSessionOptions(
        ///     env: new Dictionary&lt;string, string&gt; { ["APP_ENV"] = "dev" },
        ///     strictEnv: false);
        /// </code>
        /// </example>
        /// </remarks>
        public SshSessionOptions(
            IReadOnlyDictionary<string, string>? env = null,
            bool? strictEnv = null,
            SshTerminalOptions? terminal = null,
            int maxStdoutBytes = 16 * 1024 * 1024,
            int maxStderrBytes = 16 * 1024 * 1024,
            int maxCombinedOutputBytes = 16 * 1024 * 1024)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maxStdoutBytes);
            ArgumentOutOfRangeException.ThrowIfNegative(maxStderrBytes);
            ArgumentOutOfRangeException.ThrowIfNegative(maxCombinedOutputBytes);
            this.Env = env ?? new Dictionary<string, string>(StringComparer.Ordinal);
            this.StrictEnv = strictEnv;
            this.Terminal = terminal;
            this.MaxStdoutBytes = maxStdoutBytes;
            this.MaxStderrBytes = maxStderrBytes;
            this.MaxCombinedOutputBytes = maxCombinedOutputBytes;
        }

        /// <summary>
        /// Gets the per-session environment overrides.
        /// </summary>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var options = new SshSessionOptions(env: new Dictionary&lt;string, string&gt; { ["X"] = "1" });
        /// var env = options.Env;
        /// </code>
        /// </example>
        /// </remarks>
        public IReadOnlyDictionary<string, string> Env
        {
            get;
        }

        /// <summary>
        /// Gets a value indicating whether env rejection should fail this session.
        /// </summary>
        /// <remarks>
        /// <example>
        /// <code lang="csharp">
        /// var options = new SshSessionOptions(strictEnv: true);
        /// bool? strict = options.StrictEnv;
        /// </code>
        /// </example>
        /// </remarks>
        public bool? StrictEnv
        {
            get;
        }

        /// <summary>
        /// Gets optional terminal settings for a PTY or interactive shell.
        /// </summary>
        public SshTerminalOptions? Terminal
        {
            get;
        }

        /// <summary>Gets the maximum stdout bytes retained while collecting a command result.</summary>
        public int MaxStdoutBytes
        {
            get;
        }

        /// <summary>Gets the maximum stderr bytes retained while collecting a command result.</summary>
        public int MaxStderrBytes
        {
            get;
        }

        /// <summary>Gets the maximum combined stdout and stderr bytes retained while collecting a command result.</summary>
        public int MaxCombinedOutputBytes
        {
            get;
        }
    }
}
