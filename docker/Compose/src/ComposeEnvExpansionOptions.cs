namespace Neotales.Docker.Compose
{

    /// <summary>Controls deterministic environment expansion for Compose sources.</summary>
    public sealed record ComposeEnvExpansionOptions
    {
        /// <summary>Gets a value indicating whether gets whether Bash-style variable expansion runs before YAML parsing.</summary>
        public bool Enabled { get; init; } = true;

        /// <summary>Gets a value indicating whether gets whether explicit <c>$(command)</c> substitution is enabled.</summary>
        public bool CommandSubstitution
        {
            get; init;
        }

        /// <summary>Gets the optional shell used for command substitution.</summary>
        public string? Shell
        {
            get; init;
        }

        /// <summary>
        /// Gets an optional deterministic resolver invoked before the builder environment.
        /// </summary>
        public Func<string, string?>? ResolveVariable
        {
            get; init;
        }

        /// <summary>Gets an optional command allow-list resolver.</summary>
        public Func<string, string?>? ResolveCommand
        {
            get; init;
        }
    }
}
