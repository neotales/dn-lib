using System.Text;
using System.Text.Json;

using Neotales.Docker.BuildKit;

namespace Neotales.Docker.Bake
{
    /// <summary>Translates resolved Bake fields into the existing BuildKit request types.</summary>
    internal static class BakeRequestCompiler
    {
        /// <summary>Compiles the supported fields without host input reads.</summary>
        /// <param name="target">The resolved target.</param>
        /// <param name="workingDirectory">The absolute base for relative paths.</param>
        /// <returns>The compiled request.</returns>
        internal static BakeBuildRequest Compile(BakeTarget target, string workingDirectory)
        {
            ArgumentNullException.ThrowIfNull(target);
            var root = Path.GetFullPath(workingDirectory);
            foreach (var key in target.Options.Keys)
            {
                if (key is not ("description" or "cache-from" or "cache-to" or "secret" or "ssh" or "attest" or "output" or "contexts" or "labels"))
                    throw new BakeException($"Bake execution does not support target field '{key}'.");
            }

            var context = LocalPath(target.Context ?? ".", root);
            var dockerfile = LocalPath(target.Dockerfile ?? "Dockerfile", context);
            var frontend = new Dictionary<string, string>(StringComparer.Ordinal) { ["filename"] = "Dockerfile" };
            foreach (var argument in target.Args)
                frontend[$"build-arg:{argument.Key}"] = argument.Value;
            foreach (var label in Map(target, "labels"))
                frontend[$"label:{label.Key}"] = label.Value;
            if (target.Stage is not null)
                frontend["target"] = target.Stage;
            if (target.Pull == true)
                frontend["image-resolve-mode"] = "pull";
            if (target.NoCache == true)
                frontend["no-cache"] = string.Empty;

            var attestations = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in Entries(target, "attest"))
            {
                var type = TakeRequired(entry, "type");
                if (entry.Remove("disabled", out var disabled) && disabled == "true")
                {
                    attestations.Remove(type);
                    continue;
                }

                attestations[type] = Csv(entry);
            }

            var secrets = new Dictionary<string, BakeSecretSource>(StringComparer.Ordinal);
            foreach (var entry in Entries(target, "secret"))
            {
                var id = TakeRequired(entry, "id");
                var type = entry.GetValueOrDefault("type", entry.ContainsKey("env") ? "env" : "file");
                var source = entry.GetValueOrDefault("src") ?? entry.GetValueOrDefault("source");
                var variable = entry.GetValueOrDefault("env");
                if (entry.Keys.Any(key => key is not ("type" or "src" or "source" or "env")))
                    throw new BakeException("Unknown Bake secret option.");
                secrets[id] = type switch
                {
                    "env" => new BakeSecretSource(id, null, variable ?? source ?? id),
                    "file" => new BakeSecretSource(id, source is null ? null : LocalPath(source, root), null),
                    _ => throw new BakeException("Bake secrets require a file source or type=env."),
                };
            }

            var ssh = ReadSsh(target, root);
            var exports = new List<BuildKitImageExport>();
            var outputs = new List<BakeOutput>();
            var cacheOnly = false;
            foreach (var entry in Entries(target, "output"))
            {
                var type = TakeRequired(entry, "type");
                entry.Remove("dest", out var destination);
                if (type == "cacheonly")
                {
                    cacheOnly = true;
                    if (entry.Count > 0 || destination is not null)
                        throw new BakeException("cacheonly does not accept output attributes.");
                    continue;
                }

                if (destination == "-")
                    throw new BakeException("Bake stdout output is not supported; use a destination file.");
                if (entry.GetValueOrDefault("tar") == "false")
                    throw new BakeException("Directory-form OCI/docker outputs need a content-store provider; use an archive output.");
                if (type is "oci" or "tar" or "local" && destination is null)
                    throw new BakeException("Archive and local outputs require a destination.");
                if (destination is not null && type is not ("docker" or "oci" or "tar" or "local"))
                    throw new BakeException("Only archive and local outputs accept a destination.");
                var exporter = type switch
                {
                    "docker" when destination is null => "moby",
                    "image" or "registry" => "moby",
                    "local" => "tar",
                    "docker" or "oci" or "tar" => type,
                    _ => throw new BakeException("Unsupported Bake output type."),
                };
                if (type == "registry")
                    entry["push"] = "true";
                if (target.Tags.Count > 0 && exporter is "moby" or "docker" or "oci")
                    entry.TryAdd("name", string.Join(',', target.Tags));
                exports.Add(new BuildKitImageExport(exporter, entry));
                outputs.Add(new BakeOutput(type, destination is null ? null : LocalPath(destination, root)));
            }

            if (exports.Count == 0 && !cacheOnly)
            {
                var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
                if (target.Tags.Count > 0)
                    attributes["name"] = string.Join(',', target.Tags);
                exports.Add(new BuildKitImageExport("moby", attributes));
                outputs.Add(new BakeOutput("docker", null));
            }

            var contexts = Map(target, "contexts").ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var pair in contexts.ToArray())
            {
                if (pair.Value.StartsWith("target:", StringComparison.Ordinal) || pair.Value.StartsWith("oci-layout:", StringComparison.Ordinal))
                    throw new BakeException("Linked target and OCI-layout contexts are not supported by Bake execution.");
                if (!pair.Value.Contains("://", StringComparison.Ordinal) && !pair.Value.StartsWith("docker-image:", StringComparison.Ordinal))
                    contexts[pair.Key] = "local:" + LocalPath(pair.Value, root);
            }

            var solve = new BuildKitSolveOptions
            {
                FrontendAttributes = frontend,
                Attestations = attestations,
                AdditionalContexts = contexts,
                CacheImports = Entries(target, "cache-from").Select(entry => new BuildKitCacheImport(CacheType(entry), entry)).ToArray(),
                CacheExports = Entries(target, "cache-to").Select(entry => new BuildKitCacheExport(CacheType(entry), entry)).ToArray(),
                Platforms = target.Platforms.Select(BuildKitPlatform.Parse).ToArray(),
                ImageExports = exports,
                UseDefaultExporter = false,
            };
            return new BakeBuildRequest(target.Name, root, context, dockerfile, secrets.Values.ToArray(), ssh, solve, outputs);
        }

        /// <summary>Resolves a local path, refusing URLs and stdin.</summary>
        /// <param name="path">The input path.</param>
        /// <param name="root">The resolution root.</param>
        /// <returns>The absolute path.</returns>
        internal static string LocalPath(string path, string root)
        {
            if (path == "-" || path.Contains("://", StringComparison.Ordinal))
                throw new BakeException("This Bake input requires a local path, not stdin or a URL.");
            return Path.GetFullPath(path, root);
        }

        private static string CacheType(Dictionary<string, string> entry)
        {
            var type = TakeRequired(entry, "type");
            if (type == "local")
                throw new BakeException("Local cache needs a BuildKit content-store provider; use a daemon-side cache backend.");
            return type;
        }

        private static BuildKitSshMount[] ReadSsh(BakeTarget target, string root)
        {
            if (!target.Options.TryGetValue("ssh", out var value))
                return [];
            if (value.ValueKind != JsonValueKind.Array)
                throw new BakeException("Bake ssh must be an array.");
            var mounts = new Dictionary<string, BuildKitSshMount>(StringComparer.Ordinal);
            foreach (var item in value.EnumerateArray())
            {
                string id;
                string[] paths;
                if (item.ValueKind == JsonValueKind.String)
                {
                    var parts = item.GetString()!.Split('=', 2);
                    id = parts[0];
                    paths = parts.Length == 1 ? [] : parts[1].Split(',');
                }
                else if (item.ValueKind == JsonValueKind.Object)
                {
                    id = item.TryGetProperty("id", out var identifier) ? identifier.GetString() ?? "default" : "default";
                    if (item.TryGetProperty("paths", out var specifiedPaths) && specifiedPaths.ValueKind != JsonValueKind.Array)
                        throw new BakeException("Bake SSH paths must be an array of strings.");
                    paths = item.TryGetProperty("paths", out var pathArray) && pathArray.ValueKind == JsonValueKind.Array
                        ? pathArray.EnumerateArray().Select(path => path.GetString() ?? throw new BakeException("SSH paths must be strings.")).ToArray() : [];
                    if (item.EnumerateObject().Any(property => property.Name is not ("id" or "paths")))
                        throw new BakeException("Unknown Bake SSH option.");
                }
                else
                {
                    throw new BakeException("Bake ssh entries must be strings or objects.");
                }

                mounts[id] = new BuildKitSshMount(id, paths.Select(path => LocalPath(path, root)).ToArray());
            }

            return mounts.Values.ToArray();
        }

        private static Dictionary<string, string> Map(BakeTarget target, string key)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!target.Options.TryGetValue(key, out var value))
                return result;
            if (value.ValueKind != JsonValueKind.Object)
                throw new BakeException("Bake map fields must be objects.");
            foreach (var property in value.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Null)
                    continue;
                if (property.Value.ValueKind != JsonValueKind.String)
                    throw new BakeException("Bake map values must be strings.");
                result.Add(property.Name, property.Value.GetString()!);
            }

            return result;
        }

        private static IEnumerable<Dictionary<string, string>> Entries(BakeTarget target, string key)
        {
            if (!target.Options.TryGetValue(key, out var value))
                yield break;
            if (value.ValueKind != JsonValueKind.Array)
                throw new BakeException("Bake flag fields must be arrays of strings or objects.");
            foreach (var item in value.EnumerateArray())
            {
                var entry = new Dictionary<string, string>(StringComparer.Ordinal);
                if (item.ValueKind == JsonValueKind.String)
                {
                    var text = item.GetString()!;
                    if (key == "cache-from" && !text.Contains('='))
                    {
                        entry.Add("type", "registry");
                        entry.Add("ref", text);
                    }
                    else if (key == "output" && !text.Contains('='))
                    {
                        entry.Add("type", "local");
                        entry.Add("dest", text);
                    }
                    else
                    {
                        foreach (var field in ParseCsv(text))
                        {
                            var split = field.IndexOf('=');
                            if (split < 1 || !entry.TryAdd(field[..split], field[(split + 1)..]))
                                throw new BakeException("Bake flags require distinct key=value attributes.");
                        }
                    }
                }
                else if (item.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in item.EnumerateObject())
                    {
                        if (property.Name == "attrs" && property.Value.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var attribute in property.Value.EnumerateObject())
                                entry.Add(attribute.Name, StringValue(attribute.Value));
                        }
                        else
                        {
                            entry.Add(property.Name, StringValue(property.Value));
                        }
                    }
                }
                else
                {
                    throw new BakeException("Bake flags must be strings or objects.");
                }

                yield return entry;
            }
        }

        private static string StringValue(JsonElement value)
            => value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => throw new BakeException("Bake flag attributes must be strings or booleans."),
            };

        private static string TakeRequired(Dictionary<string, string> entry, string key)
        {
            if (!entry.Remove(key, out var value) || string.IsNullOrWhiteSpace(value))
                throw new BakeException($"Bake flag requires '{key}'.");
            return value;
        }

        private static string Csv(Dictionary<string, string> entries)
            => string.Join(',', entries.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => Quote(pair.Key + "=" + pair.Value)));

        private static string Quote(string value)
            => value.Contains(',') || value.Contains('"') ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;

        private static IEnumerable<string> ParseCsv(string text)
        {
            var field = new StringBuilder();
            var quoted = false;
            for (var index = 0; index < text.Length; index++)
            {
                var current = text[index];
                if (current == '"')
                {
                    if (quoted && index + 1 < text.Length && text[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        quoted = !quoted;
                    }
                }
                else if (current == ',' && !quoted)
                {
                    yield return field.ToString();
                    field.Clear();
                }
                else
                {
                    field.Append(current);
                }
            }

            if (quoted)
                throw new BakeException("Bake flag contains an unterminated CSV quote.");
            yield return field.ToString();
        }
    }
}
