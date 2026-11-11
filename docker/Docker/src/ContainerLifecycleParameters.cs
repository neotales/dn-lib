using System.Globalization;

namespace Neotales.Docker
{

    /// <summary>
    /// Specifies options for starting a Docker container.
    /// </summary>
    public sealed class ContainerStartParameters
    {
        /// <summary>
        /// Gets the sequence that detaches an attached client.
        /// </summary>
        public string? DetachKeys
        {
            get; init;
        }

        /// <summary>
        /// Gets the checkpoint used to restore the container.
        /// </summary>
        public string? Checkpoint
        {
            get; init;
        }

        /// <summary>
        /// Gets the directory that stores the checkpoint.
        /// </summary>
        public string? CheckpointDirectory
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerStartParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["detachKeys"] = this.DetachKeys,
                ["checkpoint"] = this.Checkpoint,
                ["checkpoint-dir"] = this.CheckpointDirectory,
            };
        }
    }

    /// <summary>
    /// Specifies options for stopping a Docker container.
    /// </summary>
    public sealed class ContainerStopParameters
    {
        /// <summary>
        /// Gets the number of seconds to wait before killing the container.
        /// </summary>
        public uint? WaitBeforeKillSeconds
        {
            get; init;
        }

        /// <summary>
        /// Gets the signal sent to stop the container.
        /// </summary>
        public string? Signal
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerStopParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["t"] = this.WaitBeforeKillSeconds?.ToString(CultureInfo.InvariantCulture),
                ["signal"] = this.Signal,
            };
        }
    }

    /// <summary>Specifies options for restarting a Docker container.</summary>
    public sealed class ContainerRestartParameters
    {
        /// <summary>Gets seconds to wait before killing the container.</summary>
        public uint? WaitBeforeKillSeconds
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerRestartParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["t"] = this.WaitBeforeKillSeconds?.ToString(CultureInfo.InvariantCulture) };
        }
    }

    /// <summary>Specifies options for sending a signal to a Docker container.</summary>
    public sealed class ContainerKillParameters
    {
        /// <summary>Gets the signal to send.</summary>
        public string? Signal
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerKillParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["signal"] = this.Signal };
        }
    }

    /// <summary>Specifies the condition for which Docker waits.</summary>
    public sealed class ContainerWaitParameters
    {
        /// <summary>Gets the Docker wait condition.</summary>
        public string? Condition
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerWaitParameters as the query string the Engine expects, omitting anything
        /// the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?> { ["condition"] = this.Condition };
        }
    }

    /// <summary>
    /// Specifies options for removing a Docker container.
    /// </summary>
    public sealed class ContainerRemoveParameters
    {
        /// <summary>
        /// Gets whether to remove anonymous volumes.
        /// </summary>
        public bool? RemoveVolumes
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to remove the specified link.
        /// </summary>
        public bool? RemoveLinks
        {
            get; init;
        }

        /// <summary>
        /// Gets whether to force removal of a running container.
        /// </summary>
        public bool? Force
        {
            get; init;
        }

        /// <summary>
        /// Renders ContainerRemoveParameters as the query string the Engine expects, omitting
        /// anything the caller left unset.
        /// </summary>
        /// <returns>The query string, with the parameters the caller left unset omitted.</returns>
        internal IReadOnlyDictionary<string, string?> ToQuery()
        {
            return new Dictionary<string, string?>
            {
                ["v"] = this.RemoveVolumes?.ToString().ToLowerInvariant(),
                ["link"] = this.RemoveLinks?.ToString().ToLowerInvariant(),
                ["force"] = this.Force?.ToString().ToLowerInvariant(),
            };
        }
    }
}
