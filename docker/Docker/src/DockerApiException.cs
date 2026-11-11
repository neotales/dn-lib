using System.Net;

namespace Neotales.Docker
{

    /// <summary>
    /// Represents an unsuccessful response from the Docker Engine API.
    /// </summary>
    public sealed class DockerApiException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DockerApiException"/> class.
        /// <para>
        /// the failure for one response, keeping the status and the body for the caller to read.
        /// </para>
        /// </summary>
        /// <param name="statusCode">The HTTP status the Engine answered with.</param>
        /// <param name="responseBody">The body the Engine returned, kept so a caller can read a
        ///     field the exception does not model.</param>
        internal DockerApiException(HttpStatusCode statusCode, string responseBody)
            : base($"Docker API responded with status code '{statusCode}', response '{responseBody}'.")
        {
            this.StatusCode = statusCode;
            this.ResponseBody = responseBody;
        }

        /// <summary>
        /// Gets the HTTP status code returned by the Docker Engine API.
        /// </summary>
        public HttpStatusCode StatusCode
        {
            get;
        }

        /// <summary>
        /// Gets the response body returned by the Docker Engine API.
        /// </summary>
        public string ResponseBody
        {
            get;
        }

        /// <summary>
        /// Throws when the response carries a failure status, reading the body first so the message
        /// can quote it.
        /// </summary>
        /// <param name="response">The daemon's response for the operation.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static async Task ThrowIfErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.SwitchingProtocols)
            {
                return;
            }

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new DockerApiException(response.StatusCode, responseBody);
        }
    }
}
