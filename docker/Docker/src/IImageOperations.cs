namespace Neotales.Docker
{

    /// <summary>
    /// Provides operations relating to Docker images.
    /// </summary>
    public interface IImageOperations
    {
        /// <summary>Reads image attestations from the Engine's containerd store, using API 1.55 or later. The legacy store reports HTTP 501 rather than an empty result.</summary>
        /// <param name="name">The image name or ID.</param>
        /// <param name="parameters">Optional platform, predicate filters, and statement-body opt-in.</param>
        /// <param name="cancellationToken">Cancels the request and body read.</param>
        /// <returns>Attestation descriptors and optionally their lossless statement JSON. An image without attestations returns an empty list.</returns>
        Task<IList<ImageAttestationStatement>> GetImageAttestationsAsync(string name, ImageAttestationParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Searches a Docker registry for images.
        /// </summary>
        /// <param name="parameters">The search options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The matching registry image summaries.</returns>
        Task<IList<ImageSearchResponse>> SearchImagesAsync(ImagesSearchParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Deletes an image.
        /// </summary>
        /// <param name="name">The image name or ID.</param>
        /// <param name="parameters">The delete options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The deleted and untagged image references.</returns>
        Task<IList<ImageDeleteResponse>> DeleteImageAsync(string name, ImageDeleteParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets images known to the Docker Engine.
        /// </summary>
        /// <param name="parameters">The list options.</param>
        /// <param name="cancellationToken">A token that cancels the request.</param>
        /// <returns>The matching image summaries.</returns>
        Task<IList<ImagesListResponse>> ListImagesAsync(ImagesListParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Pulls an image and streams progress updates from the Docker Engine.
        /// </summary>
        /// <param name="parameters">The image and optional registry authentication.</param>
        /// <param name="cancellationToken">A token that cancels the request and response stream.</param>
        /// <returns>The pull progress updates.</returns>
        IAsyncEnumerable<ImagePullResponse> PullImageAsync(ImagePullParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Loads images from a tar archive and streams Docker Engine progress updates.
        /// </summary>
        /// <param name="archive">The tar archive to load. The caller retains ownership of the stream.</param>
        /// <param name="parameters">The image-load options.</param>
        /// <param name="cancellationToken">A token that cancels the request and response stream.</param>
        /// <returns>The image-load progress updates.</returns>
        IAsyncEnumerable<ImageLoadResponse> LoadImageAsync(Stream archive, ImageLoadParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Builds an image from a tarred build context and streams Docker Engine output.
        /// </summary>
        /// <param name="context">The tarred build context. The caller retains ownership of the stream.</param>
        /// <param name="parameters">The build options.</param>
        /// <param name="cancellationToken">A token that cancels the request and response stream.</param>
        /// <returns>The image-build progress updates.</returns>
        IAsyncEnumerable<ImageBuildResponse> BuildImageAsync(Stream context, ImageBuildParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>
        /// Writes a tar archive containing the requested images directly to a stream.
        /// </summary>
        /// <param name="parameters">The images and optional target platform.</param>
        /// <param name="destination">The destination that receives the raw archive.</param>
        /// <param name="cancellationToken">A token that cancels the request and response stream.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task SaveImagesAsync(
            ImageSaveParameters parameters,
            Stream destination,
            CancellationToken cancellationToken = default);

        /// <summary>Gets detailed information about an image.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ImageInspectResponse> InspectImageAsync(string name, CancellationToken cancellationToken = default);

        /// <summary>Gets the layer history of an image.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<IList<ImageHistoryResponse>> GetImageHistoryAsync(string name, CancellationToken cancellationToken = default);

        /// <summary>Creates or updates an image tag.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task TagImageAsync(string name, ImageTagParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Removes unused images.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ImagePruneResponse> PruneImagesAsync(ImagePruneParameters? parameters = null, CancellationToken cancellationToken = default);

        /// <summary>Pushes an image and streams registry progress updates.</summary>
        /// <param name="name">The resource name. Names are compared ordinally, so case is
        ///     significant.</param>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One push frame per read, until the caller stops or the push does.</returns>
        IAsyncEnumerable<ImagePullResponse> PushImageAsync(
            string name,
            ImagePushParameters? parameters = null,
            CancellationToken cancellationToken = default);

        /// <summary>Creates an image from a container's changes.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        Task<ImageCommitResponse> CommitContainerChangesAsync(ImageCommitParameters parameters, CancellationToken cancellationToken = default);

        /// <summary>Imports an image from a remote source and streams Docker progress.</summary>
        /// <param name="parameters">The request parameters. A null value sends no parameters,
        ///     which some endpoints do not allow.</param>
        /// <param name="cancellationToken">Cancels the operation. The session or the solve is
        ///     abandoned rather than left half done.</param>
        /// <returns>One import frame per read, until the caller stops or the import does.</returns>
        IAsyncEnumerable<ImagePullResponse> ImportImageAsync(ImageImportParameters parameters, CancellationToken cancellationToken = default);
    }
}
