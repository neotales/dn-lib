namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Reads the `Control.Info` response protobuf.
    /// </summary>
    internal static class BuildKitInfo
    {
        /// <summary>
        /// Decodes the capability report out of a `Control.Info` response body.
        /// </summary>
        /// <param name="payload">One message payload, which is the part of a frame that is not
        ///     its header.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static BuildKitCapability Read(ReadOnlySpan<byte> payload)
        {
            var version = Protobuf.ReadBytesField(payload, 1);
            var package = Protobuf.ReadStringField(version, 1);
            var revision = Protobuf.ReadStringField(version, 3) ?? string.Empty;
            var reported = Protobuf.ReadStringField(version, 2);
            if (string.IsNullOrWhiteSpace(package) || string.IsNullOrWhiteSpace(reported))
                throw new BuildKitException("BuildKit Info response did not include a package and version.");

            return new BuildKitCapability(package, reported, revision);
        }
    }
}
