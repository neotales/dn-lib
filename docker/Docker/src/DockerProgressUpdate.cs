using System.Text.RegularExpressions;

namespace Neotales.Docker
{

    /// <summary>Describes the state of one Docker operation progress update.</summary>
    public enum DockerProgressState
    {
        /// <summary>The Running value.</summary>
        Running,

        /// <summary>The Completed value.</summary>
        Completed,

        /// <summary>The Failed value.</summary>
        Failed,
    }

    /// <summary>Provides a transport-neutral, correlation-safe Docker progress record.</summary>
    public sealed record DockerProgressUpdate(
        string OperationId,
        string Operation,
        string Resource,
        string? ItemId,
        string? Message,
        string? Detail,
        DockerProgressState State,
        string? Error)
    {
        private static readonly Regex secretAssignment = new(
            "(?i)\\b(password|token|authorization|identitytoken|registrytoken|secret)\\b\\s*([=:])\\s*(?:\"[^\"]*\"|(?:Bearer\\s+)?\\S+)",
            RegexOptions.Compiled);

        /// <summary>Gets an optional caller-defined scope, such as a Compose service.</summary>
        public string? Scope
        {
            get; init;
        }

        /// <summary>Gets a value indicating whether this is the terminal state for an operation.</summary>
        public bool IsTerminal
            => this.State is DockerProgressState.Completed or DockerProgressState.Failed;

        /// <summary>Maps a raw image-progress frame while redacting secret-like text.</summary>
        /// <param name="operationId">The identifier the caller gave the operation, carried
        ///     through so a caller can correlate a status with the call that started it.</param>
        /// <param name="operation">The credential helper operation, which is one of get, store,
        ///     erase or list.</param>
        /// <param name="resource">The image or container the status line is about.</param>
        /// <param name="response">The daemon's response for the operation.</param>
        /// <returns>An update for a pull, with secret shaped text redacted.</returns>
        public static DockerProgressUpdate FromImage(string operationId, string operation, string resource, ImagePullResponse response)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
            ArgumentException.ThrowIfNullOrWhiteSpace(operation);
            ArgumentException.ThrowIfNullOrWhiteSpace(resource);
            ArgumentNullException.ThrowIfNull(response);
            var error = Sanitize(response.Error);
            return new DockerProgressUpdate(operationId, operation, resource, response.Id, Sanitize(response.Status), Sanitize(response.Progress), error is null ? DockerProgressState.Running : DockerProgressState.Failed, error);
        }

        /// <summary>Maps a raw image-build frame while redacting secret-like text.</summary>
        /// <param name="operationId">The identifier the caller gave the operation, carried
        ///     through so a caller can correlate a status with the call that started it.</param>
        /// <param name="resource">The image or container the status line is about.</param>
        /// <param name="response">The daemon's response for the operation.</param>
        /// <returns>An update for a build, with anything secret shaped redacted.</returns>
        public static DockerProgressUpdate FromBuild(string operationId, string resource, ImageBuildResponse response)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
            ArgumentException.ThrowIfNullOrWhiteSpace(resource);
            ArgumentNullException.ThrowIfNull(response);
            var error = Sanitize(response.Error);
            return new DockerProgressUpdate(operationId, "build", resource, null, Sanitize(response.Status ?? response.Stream), Sanitize(response.Stream), error is null ? DockerProgressState.Running : DockerProgressState.Failed, error);
        }

        /// <summary>Creates a successful terminal record after a progress stream completes without an error frame.</summary>
        /// <param name="operationId">The identifier the caller gave the operation, carried
        ///     through so a caller can correlate a status with the call that started it.</param>
        /// <param name="operation">The credential helper operation, which is one of get, store,
        ///     erase or list.</param>
        /// <param name="resource">The image or container the status line is about.</param>
        /// <returns>The update that says an operation finished without a message.</returns>
        public static DockerProgressUpdate Completed(string operationId, string operation, string resource)
            => new(operationId, operation, resource, null, "Completed", null, DockerProgressState.Completed, null);

        private static string? Sanitize(string? value)
            => value is null ? null : secretAssignment.Replace(value, "$1$2<redacted>");
    }
}
