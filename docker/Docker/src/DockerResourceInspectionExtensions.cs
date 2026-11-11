using System.Net;

namespace Neotales.Docker
{

    /// <summary>Adds non-throwing resource inspection operations to Docker Engine clients.</summary>
    public static class DockerResourceInspectionExtensions
    {
        /// <summary>Gets detailed information about a container when it exists.</summary>
        /// <remarks>Only a not-found response returns <see langword="null"/>. Other
        /// failures, including cancellation, are propagated.</remarks>
        /// <param name="operations">The container operations.</param>
        /// <param name="id">The ID or name of the container.</param>
        /// <param name="parameters">The inspection options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The container inspection response, or <see langword="null"/> when the
        /// container does not exist.</returns>
        public static Task<ContainerInspectResponse?> TryInspectContainerAsync(
            this IContainerOperations operations,
            string id,
            ContainerInspectParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(operations);
            ArgumentException.ThrowIfNullOrWhiteSpace(id);

            return operations is ContainerOperations client
                ? client.TryInspectContainerAsync(id, parameters, cancellationToken)
                : TryInspectAsync(
                    () => operations.InspectContainerAsync(id, parameters, cancellationToken));
        }

        /// <summary>Gets detailed information about an image when it exists.</summary>
        /// <remarks>Only a not-found response returns <see langword="null"/>. Other
        /// failures, including cancellation, are propagated.</remarks>
        /// <param name="operations">The image operations.</param>
        /// <param name="name">The image name or ID.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The image inspection response, or <see langword="null"/> when the
        /// image does not exist.</returns>
        public static Task<ImageInspectResponse?> TryInspectImageAsync(
            this IImageOperations operations,
            string name,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(operations);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            return operations is ImageOperations client
                ? client.TryInspectImageAsync(name, cancellationToken)
                : TryInspectAsync(
                    () => operations.InspectImageAsync(name, cancellationToken));
        }

        private static async Task<TResponse?> TryInspectAsync<TResponse>(
            Func<Task<TResponse>> inspect)
            where TResponse : class
        {
            try
            {
                return await inspect().ConfigureAwait(false);
            }
            catch (DockerApiException exception)
                when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        }
    }
}
