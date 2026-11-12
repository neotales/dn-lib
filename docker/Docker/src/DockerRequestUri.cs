namespace Neotales.Docker
{

    /// <summary>Builds the request URIs the client sends, so a path is escaped once rather than by every call site.</summary>
    internal static class DockerRequestUri
    {
        /// <summary>
        /// Builds the request URI for one endpoint path and query, without letting a path escape its
        /// own segment.
        /// </summary>
        /// <param name="endpoint">The Engine endpoint this transport dials.</param>
        /// <param name="apiVersion">The Engine API version to request, or null to let the
        ///     daemon's own version stand.</param>
        /// <param name="path">The path, relative to the endpoint's root, that the request
        ///     addresses.</param>
        /// <param name="query">The query string values, already rendered as strings.</param>
        /// <returns>The value the Engine returned.</returns>
        public static Uri Build(
            Uri endpoint,
            Version? apiVersion,
            string path,
            IEnumerable<KeyValuePair<string, string?>>? query = null)
        {
            ArgumentNullException.ThrowIfNull(endpoint);
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            var builder = new UriBuilder(endpoint);
            var endpointPath = builder.Path.TrimEnd('/');
            var apiPrefix = apiVersion is null ? string.Empty : $"/v{apiVersion}";
            builder.Path = $"{endpointPath}{apiPrefix}/{path.TrimStart('/')}";
            builder.Query = query is null
                ? string.Empty
                : string.Join(
                    "&",
                    query
                        .Where(static pair => pair.Value is not null)
                        .Select(static pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}"));
            return builder.Uri;
        }
    }
}
