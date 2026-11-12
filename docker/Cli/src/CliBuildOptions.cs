using Neotales.Docker.BuildKit;

namespace Neotales.Docker.Cli
{
    /// <summary>Maps command-line build flags onto the library's Dockerfile frontend request.</summary>
    internal static class CliBuildOptions
    {
        /// <summary>Creates a solve request for the default Engine BuildKit driver.</summary>
        /// <param name="tag">The optional image tag.</param>
        /// <param name="target">The optional Dockerfile stage.</param>
        /// <param name="platform">The optional OCI platform list.</param>
        /// <param name="noCache">Whether the frontend should ignore build cache.</param>
        /// <param name="pull">Whether to resolve base images afresh.</param>
        /// <param name="arguments">Build argument values.</param>
        /// <param name="labels">Image labels.</param>
        /// <param name="cacheFrom">Registry cache references.</param>
        /// <returns>The library solve options; nothing is sent here.</returns>
        internal static BuildKitSolveOptions Create(string? tag, string? target, string? platform, bool noCache, bool pull, IReadOnlyDictionary<string, string>? arguments, IReadOnlyDictionary<string, string>? labels, IReadOnlyList<string>? cacheFrom)
        {
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(target))
                attributes["target"] = target;
            if (noCache)
                attributes["no-cache"] = string.Empty;
            if (pull)
                attributes["image-resolve-mode"] = "pull";
            foreach (var pair in arguments ?? new Dictionary<string, string>())
                attributes["build-arg:" + pair.Key] = pair.Value;
            foreach (var pair in labels ?? new Dictionary<string, string>())
                attributes["label:" + pair.Key] = pair.Value;
            return new BuildKitSolveOptions
            {
                FrontendAttributes = attributes,
                Platforms = string.IsNullOrWhiteSpace(platform) ? [] : BuildKitPlatform.ParseList(platform),
                CacheImports = (cacheFrom ?? []).Select(reference => new BuildKitCacheImport("registry", new Dictionary<string, string> { ["ref"] = reference })).ToArray(),
                ImageExports = string.IsNullOrWhiteSpace(tag) ? [] : [new BuildKitImageExport("moby", new Dictionary<string, string> { ["name"] = tag })],
            };
        }
    }
}
