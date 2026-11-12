namespace Neotales.Docker
{

    /// <inheritdoc/>
    internal sealed class ImageOperations : IImageOperations
    {
        private readonly DockerClient client;

        /// <summary>
        /// Initializes a new instance of the <see cref="ImageOperations"/> class.
        /// <para>
        /// the operations for the Engine's image endpoints.
        /// </para>
        /// </summary>
        /// <param name="client">The client the operations send their requests through.</param>
        public ImageOperations(DockerClient client)
        {
            this.client = client;
        }

        /// <inheritdoc/>
        public async Task<IList<ImageDeleteResponse>> DeleteImageAsync(string name, ImageDeleteParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(parameters);

            var response = await this.client.SendAsync<ImageDeleteResponse[]>(
                HttpMethod.Delete,
                $"images/{Uri.EscapeDataString(name)}",
                parameters.ToQuery(),
                cancellationToken).ConfigureAwait(false);
            return response;
        }

        /// <inheritdoc/>
        public async Task<IList<ImagesListResponse>> ListImagesAsync(ImagesListParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);

            var images = await this.client.SendAsync<ImagesListResponse[]>(HttpMethod.Get, "images/json", parameters.ToQuery(), cancellationToken).ConfigureAwait(false);
            return images;
        }

        /// <inheritdoc/>
        public Task<ImageInspectResponse> InspectImageAsync(string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            return this.client.SendAsync<ImageInspectResponse>(HttpMethod.Get, $"images/{Uri.EscapeDataString(name)}/json", cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<ImageAttestationStatement>> GetImageAttestationsAsync(string name, ImageAttestationParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return await this.client.SendAsync<ImageAttestationStatement[]>(HttpMethod.Get, $"images/{Uri.EscapeDataString(name)}/attestations", (parameters ?? new ImageAttestationParameters()).ToQuery(), cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IList<ImageHistoryResponse>> GetImageHistoryAsync(string name, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            var response = await this.client.SendAsync<ImageHistoryResponse[]>(HttpMethod.Get, $"images/{Uri.EscapeDataString(name)}/history", cancellationToken).ConfigureAwait(false);
            return response;
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ImagePullResponse> PullImageAsync(ImagePullParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.FromImage);

            var headers = parameters.Authentication is null
                ? null
                : new Dictionary<string, string>
                {
                    ["X-Registry-Auth"] = parameters.Authentication.ToHeaderValue(),
                };
            return this.client.SendStreamAsync<ImagePullResponse>(HttpMethod.Post, "images/create", parameters.ToQuery(), headers, null, cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ImageLoadResponse> LoadImageAsync(Stream archive, ImageLoadParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(archive);
            ArgumentNullException.ThrowIfNull(parameters);
            if (!archive.CanRead)
                throw new ArgumentException("The image archive stream must be readable.", nameof(archive));

            var content = new DockerStreamContent(archive);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-tar");
            return this.client.SendStreamAsync<ImageLoadResponse>(HttpMethod.Post, "images/load", parameters.ToQuery(), null, content, cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ImageBuildResponse> BuildImageAsync(Stream context, ImageBuildParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(parameters);
            if (!context.CanRead)
                throw new ArgumentException("The build context stream must be readable.", nameof(context));

            var content = new DockerStreamContent(context);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-tar");
            return this.client.SendStreamAsync<ImageBuildResponse>(
                HttpMethod.Post,
                "build",
                parameters.ToQuery(),
                parameters.ToHeaders(),
                content,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task SaveImagesAsync(
            ImageSaveParameters parameters,
            Stream destination,
            CancellationToken cancellationToken = default)
        {
            ValidateSaveParameters(parameters);
            ArgumentNullException.ThrowIfNull(destination);
            return this.client.SendRawStreamAsync(
                HttpMethod.Get,
                "images/get",
                parameters.ToQuery(),
                destination,
                cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<IList<ImageSearchResponse>> SearchImagesAsync(ImagesSearchParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Term);

            var images = await this.client.SendAsync<ImageSearchResponse[]>(HttpMethod.Get, "images/search", parameters.ToQuery(), cancellationToken).ConfigureAwait(false);
            return images;
        }

        /// <inheritdoc/>
        public Task TagImageAsync(string name, ImageTagParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Repository);

            return this.client.SendAsync(HttpMethod.Post, $"images/{Uri.EscapeDataString(name)}/tag", parameters.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ImagePruneResponse> PruneImagesAsync(ImagePruneParameters? parameters = null, CancellationToken cancellationToken = default)
        {
            return this.client.SendAsync<ImagePruneResponse>(HttpMethod.Post, "images/prune", parameters?.ToQuery(), cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ImagePullResponse> PushImageAsync(
            string name,
            ImagePushParameters? parameters = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            var headers = parameters?.Authentication is null
                ? null
                : new Dictionary<string, string> { ["X-Registry-Auth"] = parameters.Authentication.ToHeaderValue() };
            return this.client.SendStreamAsync<ImagePullResponse>(
                HttpMethod.Post,
                $"images/{Uri.EscapeDataString(name)}/push",
                parameters?.ToQuery(),
                headers,
                null,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<ImageCommitResponse> CommitContainerChangesAsync(ImageCommitParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Container);
            return this.client.SendAsync<ImageCommitResponse>(HttpMethod.Post, "commit", parameters.ToQuery(), parameters.Configuration, cancellationToken);
        }

        /// <inheritdoc/>
        public IAsyncEnumerable<ImagePullResponse> ImportImageAsync(ImageImportParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentException.ThrowIfNullOrWhiteSpace(parameters.Source);
            return this.client.SendStreamAsync<ImagePullResponse>(HttpMethod.Post, "images/create", parameters.ToQuery(), null, null, cancellationToken);
        }

        /// <summary>
        /// Inspects an image, returning null when the Engine does not have it.
        /// </summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>The value the Engine returned.</returns>
        internal Task<ImageInspectResponse?> TryInspectImageAsync(
            string name,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);

            return this.client.SendOptionalAsync<ImageInspectResponse>(
                HttpMethod.Get,
                $"images/{Uri.EscapeDataString(name)}/json",
                null,
                cancellationToken);
        }

        private static void ValidateSaveParameters(ImageSaveParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            if (parameters.Names.Count == 0 || parameters.Names.Any(string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException(
                    "At least one non-empty image name is required.",
                    nameof(parameters));
            }
        }
    }
}
