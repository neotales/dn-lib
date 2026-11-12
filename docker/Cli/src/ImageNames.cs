namespace Neotales.Docker.Cli
{
    /// <summary>
    /// Splits an image reference the way <c>docker pull</c> does.
    /// </summary>
    internal static class ImageNames
    {
        /// <summary>
        /// Adds <c>latest</c> when <paramref name="image"/> has no tag or digest.
        /// </summary>
        /// <param name="image">The image argument from the command line.</param>
        /// <returns>The Engine <c>fromImage</c> and <c>tag</c> query values.</returns>
        public static PreparedImage PreparePull(string image)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(image);
            int slash = image.LastIndexOf('/');
            int digest = image.LastIndexOf('@');
            if (digest > slash)
                return new PreparedImage(image, null, false);

            int colon = image.LastIndexOf(':');
            if (colon > slash)
            {
                return new PreparedImage(
                    image[..colon],
                    image[(colon + 1)..],
                    false);
            }

            return new PreparedImage(image, "latest", true);
        }
    }

    /// <summary>
    /// An image reference prepared for the Engine pull API.
    /// </summary>
    /// <param name="FromImage">The repository sent as <c>fromImage</c>.</param>
    /// <param name="Tag">The tag sent as <c>tag</c>, when one applies.</param>
    /// <param name="UsedDefaultTag">
    /// <see langword="true"/> when the tag was defaulted to <c>latest</c>.
    /// </param>
    internal readonly record struct PreparedImage(
        string FromImage,
        string? Tag,
        bool UsedDefaultTag);
}
