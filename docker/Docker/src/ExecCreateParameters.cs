using System.Text.Json.Serialization;

namespace Neotales.Docker
{

    /// <summary>Specifies a command to execute in a running container.</summary>
    public sealed class ExecCreateParameters
    {
        /// <summary>Gets the command and its arguments.</summary>
        [JsonPropertyName("Cmd")]
        public IReadOnlyList<string> Command { get; init; } = [];

        /// <summary>Gets whether standard input is attached.</summary>
        [JsonPropertyName("AttachStdin")]
        public bool? AttachStandardInput
        {
            get; init;
        }

        /// <summary>Gets whether standard output is attached.</summary>
        [JsonPropertyName("AttachStdout")]
        public bool? AttachStandardOutput
        {
            get; init;
        }

        /// <summary>Gets whether standard error is attached.</summary>
        [JsonPropertyName("AttachStderr")]
        public bool? AttachStandardError
        {
            get; init;
        }

        /// <summary>Gets whether a TTY is allocated.</summary>
        [JsonPropertyName("Tty")]
        public bool? Tty
        {
            get; init;
        }

        /// <summary>Gets the working directory.</summary>
        [JsonPropertyName("WorkingDir")]
        public string? WorkingDirectory
        {
            get; init;
        }

        /// <summary>Gets the user to run as.</summary>
        [JsonPropertyName("User")]
        public string? User
        {
            get; init;
        }
    }
}
