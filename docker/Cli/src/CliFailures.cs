using System.Net;
using System.Text.Json;

namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Formats daemon failures the way the Docker CLI presents them.
    /// </summary>
    internal static class CliFailures
    {
        private static readonly AsyncLocal<bool> rawErrors = new();

        /// <summary>
        /// Selects raw Engine bodies or Docker CLI error lines.
        /// </summary>
        /// <param name="enabled">
        /// <see langword="true"/> to print the API body instead of a Docker CLI line.
        /// </param>
        public static void UseRawErrors(bool enabled)
        {
            rawErrors.Value = enabled;
        }

        /// <summary>
        /// Returns the line ndocker should print for <paramref name="exception"/>.
        /// </summary>
        /// <param name="exception">The failure caught by a command.</param>
        /// <returns>A single-line message without a stack trace.</returns>
        public static string Describe(Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);
            if (exception is DockerApiException api)
                return Present(api.StatusCode, api.ResponseBody);

            if (string.IsNullOrWhiteSpace(exception.Message))
                return exception.GetType().Name;

            return exception.Message;
        }

        /// <summary>
        /// Returns the line for an Engine message carried in a success body.
        /// </summary>
        /// <param name="message">The daemon message.</param>
        /// <returns>A Docker CLI line, or the message itself when raw errors are on.</returns>
        public static string DescribeMessage(string? message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return "Error response from daemon";

            if (rawErrors.Value)
                return message.Trim();

            return "Error response from daemon: " + message.Trim();
        }

        /// <summary>
        /// Returns either the raw Engine body or the Docker CLI line.
        /// </summary>
        /// <param name="statusCode">The HTTP status from the daemon.</param>
        /// <param name="responseBody">The raw response body.</param>
        /// <returns>The selected error text.</returns>
        internal static string Present(HttpStatusCode statusCode, string responseBody)
        {
            if (rawErrors.Value)
            {
                if (string.IsNullOrWhiteSpace(responseBody))
                    return statusCode.ToString();

                return responseBody.Trim();
            }

            return DescribeDaemon(statusCode, responseBody);
        }

        /// <summary>
        /// Returns the Docker CLI line for an Engine error body.
        /// </summary>
        /// <param name="statusCode">The HTTP status from the daemon.</param>
        /// <param name="responseBody">The raw response body.</param>
        /// <returns>
        /// <c>Error response from daemon:</c> followed by the JSON message.
        /// </returns>
        internal static string DescribeDaemon(
            HttpStatusCode statusCode,
            string responseBody)
        {
            string? message = ReadMessage(responseBody);
            if (string.IsNullOrWhiteSpace(message))
                message = responseBody.Trim();

            if (string.IsNullOrWhiteSpace(message))
                return $"Error response from daemon: {statusCode}";

            return "Error response from daemon: " + message.Trim();
        }

        private static string? ReadMessage(string? responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody))
                return null;

            try
            {
                using JsonDocument document = JsonDocument.Parse(responseBody);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return null;

                if (!document.RootElement.TryGetProperty(
                    "message",
                    out JsonElement message))
                    return null;

                if (message.ValueKind != JsonValueKind.String)
                    return null;

                return message.GetString();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
