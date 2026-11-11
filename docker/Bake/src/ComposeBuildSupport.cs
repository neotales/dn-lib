namespace Neotales.Docker.Bake
{

    /// <summary>
    /// Names the Buildx pieces missing from a Compose build.
    /// </summary>
    /// <remarks>
    /// Engine <c>POST /build</c> is not Buildx. A caller that wants to know what
    /// this stack will not do reads it here rather than discovering it from a
    /// missing feature. Nothing in this type builds anything.
    /// </remarks>
    public static class ComposeBuildSupport
    {
        /// <summary>
        /// Returns the Buildx features this stack does not implement.
        /// </summary>
        /// <returns>Buildx secrets, SSH mounts, and cache export.</returns>
        public static IReadOnlyList<string> ExplainGap()
        {
            return
            [
                "Buildx secrets",
                "SSH mounts",
                "cache export",
            ];
        }
    }
}
