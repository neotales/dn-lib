using System.Text.Json;

using Neotales.Hcl;
using Neotales.Hcl.Modules;

namespace Neotales.Docker.Bake
{

    /// <summary>
    /// Parses a Docker Bake JSON or supported HCL file into an immutable plan.
    /// </summary>
    /// <remarks>
    /// HCL supports literal variable defaults and simple string interpolation; other expressions fail closed. BuildKit is never called. The
    /// parser resolves <c>inherits</c> and stops there: what a target means to a
    /// builder is not this type's business. A module block expands only through the
    /// overload that takes a caller-supplied source map; every other path refuses it
    /// and names <c>module</c>.
    /// </remarks>
    public static class BakePlanParser
    {
        private static readonly string[] HclBlockTypes = ["target", "group"];

        /// <summary>Parses bake JSON or supported HCL into groups and resolved targets without reading external variable overrides.</summary>
        /// <param name="json">The bake document text.</param>
        /// <returns>Groups and targets with <c>inherits</c> already applied.</returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="json"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="BakeException">
        /// The document is invalid, uses unsupported HCL, or names an unknown or circular inherit.
        /// </exception>
        public static BakePlan Parse(string json) => Parse(json, new Dictionary<string, string>(StringComparer.Ordinal));

        /// <summary>Parses Bake JSON or supported HCL with caller-supplied string overrides for declared HCL variables. Does not read the environment, files, or clock.</summary>
        /// <param name="json">The Bake document text.</param>
        /// <param name="variableOverrides">Case-sensitive declared variable names and string values. Overrides replace literal defaults without coercion or template expansion; omitted names use defaults. Nonempty overrides enable strict scalar equality type checking. JSON declares no HCL variables, so nonempty overrides fail closed.</param>
        /// <returns>Groups and targets with inheritance resolved.</returns>
        /// <exception cref="ArgumentNullException">Either input or an override value is null.</exception>
        /// <exception cref="BakeException">The document is invalid or unsupported, an override names an undeclared variable, a variable has neither override nor default, a comparison has mismatched types, or inheritance is unknown or circular.</exception>
        public static BakePlan Parse(string json, IReadOnlyDictionary<string, string> variableOverrides) =>
            ParseCore(json, variableOverrides, null);

        /// <summary>Parses Bake HCL with caller-supplied module sources and variable overrides. Expands module blocks, then uses the same plan path as the other overloads. Does not read the environment, files, or clock.</summary>
        /// <remarks>A module block's <c>source</c> is a key into <paramref name="moduleSources"/>, never a path, URL, or environment variable. Nested modules expand against the same map. A module's other attributes are string overrides for variables the child declares, and each child target or group label is prefixed with the module name and a dot. A missing source, a cycle, a non-string override, an override for an undeclared variable, or a duplicate label after prefixing fails closed and names what is wrong. The expanded document contains no module blocks.</remarks>
        /// <param name="json">The Bake document text.</param>
        /// <param name="variableOverrides">Case-sensitive declared variable names and string values for the outer document, with the same rules as the two-argument overload.</param>
        /// <param name="moduleSources">Case-sensitive module source names and the HCL text each name supplies. JSON has no module blocks, so nonempty sources fail closed.</param>
        /// <returns>Groups and targets with modules expanded and inheritance resolved.</returns>
        /// <exception cref="ArgumentNullException">Any input, an override value, or a source text is null.</exception>
        /// <exception cref="BakeException">The document is invalid or unsupported, a module fails as described in the remarks, or inheritance is unknown or circular.</exception>
        public static BakePlan Parse(
            string json,
            IReadOnlyDictionary<string, string> variableOverrides,
            IReadOnlyDictionary<string, string> moduleSources)
        {
            ArgumentNullException.ThrowIfNull(moduleSources);
            return ParseCore(json, variableOverrides, moduleSources);
        }

        private static BakePlan ParseCore(
            string json,
            IReadOnlyDictionary<string, string> variableOverrides,
            IReadOnlyDictionary<string, string>? moduleSources)
        {
            ArgumentNullException.ThrowIfNull(json);
            ArgumentNullException.ThrowIfNull(variableOverrides);
            var first = FirstSignificant(json);
            if (first == '\0')
                throw new BakeException("Bake JSON is invalid.");
            if (first != '{' && first != '[')
            {
                try
                {
                    var hcl = HclParser.Parse(json.TrimStart('\uFEFF'));
                    if (moduleSources is not null)
                        hcl = HclModuleExpander.Expand(hcl, moduleSources);
                    json = MapHcl(HclEvaluator.Evaluate(hcl, variableOverrides)).GetRawText();
                }
                catch (Exception exception) when (exception is HclParseException or InvalidOperationException)
                {
                    throw new BakeException(exception.Message, exception);
                }
            }
            else if (variableOverrides.Count != 0)
            {
                throw new BakeException($"Unsupported HCL override for undeclared variable '{variableOverrides.Keys.First()}'.");
            }
            else if (moduleSources is { Count: > 0 })
            {
                throw new BakeException($"Bake JSON does not support module source '{moduleSources.Keys.First()}'.");
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json);
            }
            catch (JsonException exception)
            {
                throw new BakeException("Bake JSON is invalid.", exception);
            }

            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    throw new BakeException("Bake JSON must be an object.");
                }

                var rawTargets = ReadTargets(root);
                var groups = ReadGroups(root, rawTargets);
                var targets = ResolveTargets(rawTargets);
                return new BakePlan(groups, targets);
            }
        }

        private static JsonElement WriteJson(Action<Utf8JsonWriter> write)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
                write(writer);
            using var document = JsonDocument.Parse(stream.ToArray());
            return document.RootElement.Clone();
        }

        private static JsonElement MapHcl(HclDocument document)
        {
            return WriteJson(writer =>
            {
                writer.WriteStartObject();
                foreach (var type in HclBlockTypes)
                {
                    writer.WriteStartObject(type);
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var block in document.Blocks.Where(block => block.Type == type))
                    {
                        if (!names.Add(block.Labels[0]))
                            throw new BakeException($"Duplicate HCL {type} block.");
                        writer.WriteStartObject(block.Labels[0]);
                        var fields = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var attribute in block.Attributes)
                        {
                            if (!fields.Add(attribute.Name))
                                throw new BakeException($"Duplicate HCL attribute '{attribute.Name}'.");
                            var kind = (type, attribute.Name) switch
                            {
                                ("group", "targets") => "list",
                                ("target", "context" or "dockerfile" or "target" or "description") => "string",
                                ("target", "tags" or "platforms" or "inherits") => "list",
                                ("target", "args" or "labels" or "contexts") => "map",
                                ("target", "cache-from" or "cache-to" or "secret" or "ssh" or "attest" or "output") => "flags",
                                ("target", "no-cache" or "pull") => "bool",
                                _ => throw new BakeException($"Unsupported HCL {type} attribute '{attribute.Name}'."),
                            };
                            var value = attribute.Value;
                            var valid = kind switch
                            {
                                "flags" => value.Kind == "list" && value.Items.All(item => item.Kind == "string" || IsHclStringMap(item)),
                                "list" => value.Kind == "list" && value.Items.All(item => item.Kind == "string"),
                                "map" => IsHclStringMap(value),
                                _ => value.Kind == kind,
                            };
                            if (!valid)
                                throw new BakeException($"HCL attribute '{attribute.Name}' must be a {kind} of the supported literal type.");
                            writer.WritePropertyName(attribute.Name);
                            WriteHclValue(writer, value);
                        }

                        writer.WriteEndObject();
                    }

                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
            });
        }

        private static bool IsHclStringMap(HclValue value) =>
            value.Kind == "map" && value.Entries.All(entry => entry.Value.Kind == "string");

        private static void WriteHclValue(Utf8JsonWriter writer, HclValue value)
        {
            switch (value.Kind)
            {
                case "string":
                    writer.WriteStringValue(value.Text);
                    break;
                case "bool":
                    writer.WriteBooleanValue(value.Boolean);
                    break;
                case "list":
                    writer.WriteStartArray();
                    foreach (var item in value.Items)
                        WriteHclValue(writer, item);
                    writer.WriteEndArray();
                    break;
                case "map":
                    writer.WriteStartObject();
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var entry in value.Entries)
                    {
                        if (!keys.Add(entry.Name))
                            throw new BakeException("Duplicate HCL map key.");
                        writer.WriteString(entry.Name, entry.Value.Text);
                    }

                    writer.WriteEndObject();
                    break;
            }
        }

        /// <summary>
        /// The first character that is not whitespace, or <c>'\0'</c> when the
        /// document is nothing but whitespace.
        /// </summary>
        /// <remarks>
        /// A UTF-8 byte order mark is skipped, because a document that begins with
        /// one is JSON and saying otherwise would reject a file that every other
        /// reader in the tool chain accepts.
        /// </remarks>
        /// <param name="json">The bake document text.</param>
        /// <returns>The first significant character, or <c>'\0'</c>.</returns>
        private static char FirstSignificant(string json)
        {
            var index = 0;
            if (json.Length > 0 && json[0] == '\uFEFF')
            {
                index = 1;
            }

            while (index < json.Length && char.IsWhiteSpace(json[index]))
            {
                index++;
            }

            if (index >= json.Length)
            {
                return '\0';
            }

            return json[index];
        }

        private static Dictionary<string, RawTarget> ReadTargets(JsonElement root)
        {
            var targets = new Dictionary<string, RawTarget>(StringComparer.Ordinal);
            if (!root.TryGetProperty("target", out var targetElement))
            {
                return targets;
            }

            if (targetElement.ValueKind == JsonValueKind.Null)
            {
                return targets;
            }

            if (targetElement.ValueKind != JsonValueKind.Object)
            {
                throw new BakeException("Bake property 'target' must be an object.");
            }

            foreach (var property in targetElement.EnumerateObject())
            {
                if (property.Name.Length == 0)
                {
                    throw new BakeException("Bake target name is empty.");
                }

                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    throw new BakeException($"Bake target '{property.Name}' must be an object.");
                }

                targets.Add(property.Name, ReadTarget(property.Name, property.Value));
            }

            return targets;
        }

        private static RawTarget ReadTarget(string name, JsonElement element)
        {
            var inherits = ReadStringList(element, $"target '{name}'", "inherits") ?? [];
            foreach (var parent in inherits)
            {
                if (parent.Length == 0)
                {
                    throw new BakeException($"Bake target '{name}' inherits an empty name.");
                }
            }

            return new RawTarget
            {
                Context = ReadString(element, name, "context"),
                Dockerfile = ReadString(element, name, "dockerfile"),
                Tags = ReadStringList(element, $"target '{name}'", "tags"),
                Args = ReadArgs(element, name),
                Platforms = ReadStringList(element, $"target '{name}'", "platforms"),
                Stage = ReadString(element, name, "target"),
                NoCache = ReadBool(element, name, "no-cache"),
                Pull = ReadBool(element, name, "pull"),
                Inherits = inherits,
                Options = element.EnumerateObject()
                    .Where(property => property.Name is not ("context" or "dockerfile" or "tags" or "args" or "platforms" or "target" or "no-cache" or "pull" or "inherits"))
                    .ToDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal),
            };
        }

        private static BakeGroup[] ReadGroups(
            JsonElement root,
            IReadOnlyDictionary<string, RawTarget> targets)
        {
            if (!root.TryGetProperty("group", out var groupElement))
            {
                return [];
            }

            if (groupElement.ValueKind == JsonValueKind.Null)
            {
                return [];
            }

            if (groupElement.ValueKind != JsonValueKind.Object)
            {
                throw new BakeException("Bake property 'group' must be an object.");
            }

            var groups = new List<BakeGroup>();
            foreach (var property in groupElement.EnumerateObject())
            {
                if (property.Name.Length == 0)
                {
                    throw new BakeException("Bake group name is empty.");
                }

                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    throw new BakeException($"Bake group '{property.Name}' must be an object.");
                }

                groups.Add(ReadGroup(property.Name, property.Value, targets));
            }

            return [.. groups];
        }

        private static BakeGroup ReadGroup(
            string name,
            JsonElement element,
            IReadOnlyDictionary<string, RawTarget> targets)
        {
            var listed = ReadStringList(element, $"group '{name}'", "targets");
            if (listed is null)
            {
                throw new BakeException($"Bake group '{name}' property 'targets' must be an array of strings.");
            }

            foreach (var targetName in listed)
            {
                if (!targets.ContainsKey(targetName))
                {
                    throw new BakeException($"Bake group '{name}' lists '{targetName}', which is not a target.");
                }
            }

            return new BakeGroup(name, listed);
        }

        private static string? ReadString(
            JsonElement element,
            string targetName,
            string property)
        {
            if (!element.TryGetProperty(property, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind != JsonValueKind.String)
            {
                throw new BakeException($"Bake target '{targetName}' property '{property}' must be a string.");
            }

            return value.GetString();
        }

        private static bool? ReadBool(
            JsonElement element,
            string targetName,
            string property)
        {
            if (!element.TryGetProperty(property, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new BakeException($"Bake target '{targetName}' property '{property}' must be a boolean.");
            }

            return value.GetBoolean();
        }

        private static List<string>? ReadStringList(
            JsonElement element,
            string owner,
            string property)
        {
            if (!element.TryGetProperty(property, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                throw new BakeException($"Bake {owner} property '{property}' must be an array of strings.");
            }

            var items = new List<string>();
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    throw new BakeException($"Bake {owner} property '{property}' must be an array of strings.");
                }

                var text = item.GetString();
                if (text is null)
                {
                    throw new BakeException($"Bake {owner} property '{property}' must be an array of strings.");
                }

                items.Add(text);
            }

            return items;
        }

        private static Dictionary<string, string?>? ReadArgs(
            JsonElement element,
            string targetName)
        {
            if (!element.TryGetProperty("args", out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new BakeException($"Bake target '{targetName}' property 'args' must be an object.");
            }

            var args = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Null)
                {
                    args.Add(property.Name, null);
                    continue;
                }

                if (property.Value.ValueKind != JsonValueKind.String)
                {
                    throw new BakeException(
                        $"Bake target '{targetName}' arg '{property.Name}' must be a string.");
                }

                args.Add(property.Name, property.Value.GetString());
            }

            return args;
        }

        private static BakeTarget[] ResolveTargets(
            Dictionary<string, RawTarget> rawTargets)
        {
            var cache = new Dictionary<string, MergedTarget>(StringComparer.Ordinal);
            var stack = new List<string>();
            var targets = new List<BakeTarget>(rawTargets.Count);
            foreach (var name in rawTargets.Keys)
            {
                var fields = ResolveFields(name, rawTargets, cache, stack);
                targets.Add(fields.Freeze(name));
            }

            return [.. targets];
        }

        private static MergedTarget ResolveFields(
            string name,
            Dictionary<string, RawTarget> rawTargets,
            Dictionary<string, MergedTarget> cache,
            List<string> stack)
        {
            if (cache.TryGetValue(name, out var existing))
            {
                return existing;
            }

            if (stack.Contains(name))
            {
                throw new BakeException($"Bake target '{name}' has a circular inherits list.");
            }

            if (!rawTargets.TryGetValue(name, out var raw))
            {
                throw new BakeException($"Bake target '{name}' is not defined.");
            }

            stack.Add(name);
            var fields = new MergedTarget();
            foreach (var parentName in raw.Inherits)
            {
                if (!rawTargets.ContainsKey(parentName))
                {
                    throw new BakeException(
                        $"Bake target '{name}' inherits '{parentName}', which is not defined.");
                }

                fields.Overlay(ResolveFields(parentName, rawTargets, cache, stack));
            }

            fields.Overlay(raw);
            stack.RemoveAt(stack.Count - 1);
            cache.Add(name, fields);
            return fields;
        }

        /// <summary>A target exactly as the document wrote it, before inheritance.</summary>
        private sealed class RawTarget
        {
            public Dictionary<string, JsonElement> Options { get; set; } = new(StringComparer.Ordinal);

            public string? Context
            {
                get;
                set;
            }

            public string? Dockerfile
            {
                get;
                set;
            }

            public List<string>? Tags
            {
                get;
                set;
            }

            public Dictionary<string, string?>? Args
            {
                get;
                set;
            }

            public List<string>? Platforms
            {
                get;
                set;
            }

            public string? Stage
            {
                get;
                set;
            }

            public bool? NoCache
            {
                get;
                set;
            }

            public bool? Pull
            {
                get;
                set;
            }

            public List<string> Inherits { get; set; } = [];
        }

        /// <summary>
        /// A target with its parents overlaid, where a field is only replaced when
        /// the overlay actually carries one.
        /// </summary>
        private sealed class MergedTarget
        {
            public Dictionary<string, JsonElement> Options { get; } = new(StringComparer.Ordinal);

            public string? Context
            {
                get;
                private set;
            }

            public string? Dockerfile
            {
                get;
                private set;
            }

            public List<string>? Tags
            {
                get;
                private set;
            }

            public Dictionary<string, string?>? Args
            {
                get;
                private set;
            }

            public List<string>? Platforms
            {
                get;
                private set;
            }

            public string? Stage
            {
                get;
                private set;
            }

            public bool? NoCache
            {
                get;
                private set;
            }

            public bool? Pull
            {
                get;
                private set;
            }

            public void Overlay(MergedTarget source)
            {
                this.MergeOptions(source.Options);
                this.Apply(
                    source.Context,
                    source.Dockerfile,
                    source.Tags,
                    source.Args,
                    source.Platforms,
                    source.Stage,
                    source.NoCache,
                    source.Pull);
            }

            public void Overlay(RawTarget source)
            {
                this.MergeOptions(source.Options);
                this.Apply(
                    source.Context,
                    source.Dockerfile,
                    source.Tags,
                    source.Args,
                    source.Platforms,
                    source.Stage,
                    source.NoCache,
                    source.Pull);
            }

            /// <summary>
            /// The resolved target, with the args that inheritance removed taken out.
            /// </summary>
            /// <remarks>
            /// A null arg is how a child removes a parent's arg, so it is dropped
            /// here rather than surfaced as an entry with no value.
            /// </remarks>
            /// <param name="name">The target name, which is the key it was written under.</param>
            /// <returns>The frozen target.</returns>
            public BakeTarget Freeze(string name)
            {
                var args = new Dictionary<string, string>(StringComparer.Ordinal);
                if (this.Args is not null)
                {
                    foreach (var pair in this.Args)
                    {
                        if (pair.Value is not null)
                        {
                            args.Add(pair.Key, pair.Value);
                        }
                    }
                }

                return new BakeTarget(
                    name,
                    this.Context,
                    this.Dockerfile,
                    this.Tags ?? [],
                    args,
                    this.Platforms ?? [],
                    this.Stage,
                    this.NoCache,
                    this.Pull,
                    this.Options);
            }

            private void MergeOptions(Dictionary<string, JsonElement> source)
            {
                foreach (var pair in source)
                {
                    if (pair.Value.ValueKind == JsonValueKind.Null)
                    {
                        this.Options.Remove(pair.Key);
                        continue;
                    }

                    if (this.Options.TryGetValue(pair.Key, out var previous))
                    {
                        if (pair.Key is "contexts" or "labels" && previous.ValueKind == JsonValueKind.Object && pair.Value.ValueKind == JsonValueKind.Object)
                        {
                            var values = previous.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
                            foreach (var property in pair.Value.EnumerateObject())
                                values[property.Name] = property.Value;
                            this.Options[pair.Key] = WriteJson(writer =>
                            {
                                writer.WriteStartObject();
                                foreach (var value in values)
                                {
                                    writer.WritePropertyName(value.Key);
                                    value.Value.WriteTo(writer);
                                }

                                writer.WriteEndObject();
                            });
                            continue;
                        }

                        if (pair.Key is "secret" or "ssh" or "attest" or "cache-from" && previous.ValueKind == JsonValueKind.Array && pair.Value.ValueKind == JsonValueKind.Array)
                        {
                            this.Options[pair.Key] = WriteJson(writer =>
                            {
                                writer.WriteStartArray();
                                foreach (var value in previous.EnumerateArray().Concat(pair.Value.EnumerateArray()))
                                    value.WriteTo(writer);
                                writer.WriteEndArray();
                            });
                            continue;
                        }
                    }

                    this.Options[pair.Key] = pair.Value;
                }
            }

            private void Apply(
                string? context,
                string? dockerfile,
                List<string>? tags,
                Dictionary<string, string?>? args,
                List<string>? platforms,
                string? stage,
                bool? noCache,
                bool? pull)
            {
                if (context is not null)
                {
                    this.Context = context;
                }

                if (dockerfile is not null)
                {
                    this.Dockerfile = dockerfile;
                }

                if (tags is not null)
                {
                    this.Tags = [.. tags];
                }

                if (args is not null)
                {
                    this.MergeArgs(args);
                }

                if (platforms is not null)
                {
                    this.Platforms = [.. platforms];
                }

                if (stage is not null)
                {
                    this.Stage = stage;
                }

                if (noCache.HasValue)
                {
                    this.NoCache = noCache;
                }

                if (pull.HasValue)
                {
                    this.Pull = pull;
                }
            }

            /// <summary>
            /// Merges one layer's args into the accumulated ones.
            /// </summary>
            /// <remarks>
            /// An arg set to null removes the key, which is how a child drops a
            /// parent's arg rather than overriding it with an empty string.
            /// </remarks>
            /// <param name="args">The args from the layer being overlaid.</param>
            private void MergeArgs(Dictionary<string, string?> args)
            {
                this.Args ??= new Dictionary<string, string?>(StringComparer.Ordinal);

                foreach (var pair in args)
                {
                    if (pair.Value is null)
                    {
                        this.Args.Remove(pair.Key);
                    }
                    else
                    {
                        this.Args[pair.Key] = pair.Value;
                    }
                }
            }
        }
    }
}
