namespace Neotales.Docker.BuildKit
{

    /// <summary>
    /// Reads and writes the protobuf shapes a solve request and its response are made of.
    /// </summary>
    internal static class BuildKitSolve
    {
        /// <summary>
        /// Encodes the `SolveRequest` that one Dockerfile solve is made of.
        /// </summary>
        /// <param name="reference">The solve reference the statuses are correlated by.</param>
        /// <param name="sessionId">The session id buildkitd assigned, which it echoes in every
        ///     response.</param>
        /// <param name="options">The options for the operation. A null value means the
        ///     defaults.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static byte[] Dockerfile(
            string reference,
            string sessionId,
            BuildKitSolveOptions? options = null)
        {
            var platforms = options?.Platforms ?? [];
            if ((options?.UseDefaultExporter ?? true) || (options?.ImageExports.Count ?? 0) > 0)
                RequireIndexExporter(platforms, options?.ImageExports ?? []);

            var output = new List<byte>();
            Protobuf.AppendString(output, 1, reference);
            Protobuf.AppendString(output, 5, sessionId);
            Protobuf.AppendString(output, 6, "dockerfile.v0");
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["filename"] = "Dockerfile",
            };
            foreach (var attribute in options?.FrontendAttributes
                ?? new Dictionary<string, string>(StringComparer.Ordinal))
                attributes[attribute.Key] = attribute.Value;

            // The platform list is the one attribute this type owns, so it wins over
            // a hand-written entry rather than sending the daemon two answers.
            if (platforms.Count > 0)
                attributes["platform"] = string.Join(',', platforms);

            foreach (var attestation in options?.Attestations ?? new Dictionary<string, string>())
                attributes[$"attest:{attestation.Key}"] = attestation.Value;
            foreach (var context in options?.AdditionalContexts ?? new Dictionary<string, string>())
                attributes[$"context:{context.Key}"] = context.Value;
            if (options?.AdditionalContexts.Count > 0)
                attributes["frontend.caps"] = "moby.buildkit.frontend.contexts+forward";

            if (options?.CacheImports.Count > 0)
                attributes["cache-imports"] = CacheImportsJson(options.CacheImports);

            foreach (var attribute in attributes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                AppendMapEntry(output, 7, attribute.Key, attribute.Value);

            AppendCache(output, options?.CacheExports ?? [], options?.CacheImports ?? []);
            AppendImageExports(output, options?.ImageExports ?? []);
            return [.. output];
        }

        /// <summary>
        /// Refuses a solve whose exporters cannot carry the platforms it asked for.
        /// </summary>
        /// <param name="platforms">The platforms the solve asked for, which decide whether the
        ///     result can be an index.</param>
        /// <param name="exports">The exporters this solve asked for.</param>
        internal static void RequireIndexExporter(
            IReadOnlyList<BuildKitPlatform> platforms,
            IReadOnlyList<BuildKitImageExport> exports)
        {
            if (platforms.Count < 2)
                return;

            if (exports.Any(export => BuildKitImageExport.CarriesIndex(export.Type)))
                return;

            var requested = string.Join(',', platforms);
            throw new BuildKitConfigurationException(
                $"Platforms '{requested}' need an index exporter. Request an image or " +
                "oci exporter: the docker exporter refuses a manifest list.");
        }

        /// <summary>
        /// Decodes a solve response's exporter results into a name and value map.
        /// </summary>
        /// <param name="message">The protobuf message to read.</param>
        /// <returns>The value the Engine returned.</returns>
        internal static IReadOnlyDictionary<string, string> ReadResponse(ReadOnlySpan<byte> message)
            => Protobuf.ReadStringMap(message, 1);

        private static void AppendCache(List<byte> output, IReadOnlyList<BuildKitCacheExport> exports, IReadOnlyList<BuildKitCacheImport> imports)
        {
            if (exports.Count == 0 && imports.Count == 0)
                return;

            var cache = new List<byte>();
            foreach (var export in exports)
            {
                var entry = new List<byte>();
                Protobuf.AppendString(entry, 1, export.Type);
                foreach (var attribute in export.Attributes
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    AppendMapEntry(entry, 2, attribute.Key, attribute.Value);

                Protobuf.AppendBytes(cache, 4, [.. entry]);
            }

            foreach (var import in imports)
            {
                var entry = new List<byte>();
                Protobuf.AppendString(entry, 1, import.Type);
                foreach (var attribute in import.Attributes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    AppendMapEntry(entry, 2, attribute.Key, attribute.Value);
                Protobuf.AppendBytes(cache, 5, [.. entry]);
            }

            Protobuf.AppendBytes(output, 8, [.. cache]);
        }

        private static void AppendImageExports(
            List<byte> output,
            IReadOnlyList<BuildKitImageExport> exports)
        {
            if (exports.Count == 0)
                return;

            var capture = false;
            foreach (var export in exports)
            {
                var entry = new List<byte>();
                Protobuf.AppendString(entry, 1, export.Type);
                foreach (var attribute in export.Attributes
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    AppendMapEntry(entry, 2, attribute.Key, attribute.Value);

                Protobuf.AppendBytes(output, 13, [.. entry]);
                if (BuildKitImageExport.RequiresSessionCapture(export.Type))
                    capture = true;
            }

            if (capture)
                Protobuf.AppendVarintField(output, 14, 1);
        }

        private static void AppendMapEntry(List<byte> output, int field, string key, string value)
        {
            var entry = new List<byte>();
            Protobuf.AppendString(entry, 1, key);
            Protobuf.AppendString(entry, 2, value);
            Protobuf.AppendBytes(output, field, [.. entry]);
        }

        private static string CacheImportsJson(IReadOnlyList<BuildKitCacheImport> imports)
        {
            using var stream = new MemoryStream();
            using (var writer = new System.Text.Json.Utf8JsonWriter(stream))
            {
                writer.WriteStartArray();
                foreach (var import in imports)
                {
                    writer.WriteStartObject();
                    writer.WriteString("type", import.Type);
                    writer.WriteStartObject("attrs");
                    foreach (var attribute in import.Attributes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        writer.WriteString(attribute.Key, attribute.Value);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }
    }
}
