namespace Neotales.Docker.Compose
{
    /// <summary>Expands service inheritance before service selection and typed normalization.</summary>
    public static partial class ComposeResolver
    {
        private static ComposeMappingNode ExpandExtends(ComposeMappingNode root, ComposeResolveOptions options, List<ComposeDiagnostic> diagnostics)
        {
            if (Field(root, "services") is not ComposeMappingNode services)
                return root;
            var cache = new Dictionary<string, ComposeMappingNode>(StringComparer.Ordinal);
            var active = new HashSet<string>(StringComparer.Ordinal);
            var documents = new Dictionary<string, ComposeMappingNode>(StringComparer.Ordinal);
            var mainFile = Path.GetFullPath(root.Span.FilePath);
            documents[mainFile] = root;
            var entries = services.Entries.Select(entry => entry.Value is ComposeMappingNode service
                ? entry with
                {
                    Value = ResolveService(mainFile, entry.Key.Value, service),
                } : entry).ToArray();
            return root with
            {
                Entries = root.Entries.Select(entry => entry.Key.Value == "services" ? entry with { Value = services with { Entries = entries } } : entry).ToArray(),
            };

            ComposeMappingNode ResolveService(string file, string name, ComposeMappingNode service)
            {
                var key = file + "#" + name;
                if (cache.TryGetValue(key, out var cached))
                    return cached;
                if (!active.Add(key))
                {
                    Error("CP3111", "Compose extends contains a cycle.", service.Span, name);
                    return Strip(service);
                }

                var result = Strip(service);
                if (Field(service, "extends") is { } extends)
                {
                    var parent = extends is ComposeScalarNode scalar ? scalar.Value : (Field(extends as ComposeMappingNode, "service") as ComposeScalarNode)?.Value;
                    var source = (Field(extends as ComposeMappingNode, "file") as ComposeScalarNode)?.Value;
                    if (string.IsNullOrWhiteSpace(parent))
                    {
                        Error("CP3112", "Compose extends requires a service name.", extends.Span, name);
                    }
                    else
                    {
                        var parentFile = source is null ? file : Path.GetFullPath(source, Path.GetDirectoryName(file)!);
                        if (options.RemoteBoundary is not null)
                            ComposeRemoteIncludes.RequireContained(parentFile, options.RemoteBoundary);
                        if (source?.Contains("://", StringComparison.Ordinal) == true)
                        {
                            Error("CP3113", "Remote extends files are not supported.", extends.Span, name);
                        }
                        else
                        {
                            if (!documents.TryGetValue(parentFile, out var document))
                            {
                                try
                                {
                                    var parsed = ComposeDocument.Parse(File.ReadAllText(parentFile), parentFile);
                                    diagnostics.AddRange(parsed.Diagnostics);
                                    if (parsed.Root is ComposeMappingNode mapping)
                                    {
                                        document = (ComposeMappingNode)Interpolate(mapping, options.Environment, diagnostics, "$");
                                        documents[parentFile] = document;
                                    }
                                }
                                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                                {
                                    Error("CP3114", "The Compose extends file could not be read.", extends.Span, name);
                                }
                            }

                            if (Field(Field(document, "services") as ComposeMappingNode, parent) is ComposeMappingNode inherited)
                            {
                                var resolved = ResolveService(parentFile, parent, inherited);
                                result = MergeExtendedService((ComposeMappingNode)BaseSpans(resolved, mainFile), result);
                            }
                            else
                            {
                                Error("CP3115", "The extended Compose service is not defined.", extends.Span, name);
                            }
                        }
                    }
                }

                active.Remove(key);
                cache[key] = result;
                return result;
            }

            void Error(string code, string message, ComposeSourceSpan span, string name)
                => diagnostics.Add(new(code, message, ComposeDiagnosticSeverity.Error, span, $"$.services.{name}.extends"));
        }

        private static ComposeNode? Field(ComposeMappingNode? mapping, string key)
            => mapping?.Entries.LastOrDefault(entry => entry.Key.Value == key)?.Value;

        private static ComposeMappingNode Strip(ComposeMappingNode mapping)
            => mapping with
            {
                Entries = mapping.Entries.Where(entry => entry.Key.Value != "extends").ToArray(),
            };

        private static ComposeNode BaseSpans(ComposeNode node, string file)
            => node switch
            {
                ComposeScalarNode scalar => scalar with { Span = scalar.Span with { FilePath = file } },
                ComposeSequenceNode sequence => sequence with { Span = sequence.Span with { FilePath = file }, Items = sequence.Items.Select(item => BaseSpans(item, file)).ToArray() },
                ComposeMappingNode mapping => mapping with { Span = mapping.Span with { FilePath = file }, Entries = mapping.Entries.Select(entry => new ComposeMappingEntry((ComposeScalarNode)BaseSpans(entry.Key, file), BaseSpans(entry.Value, file))).ToArray() },
                _ => node,
            };

        private static ComposeMappingNode MergeExtendedService(ComposeMappingNode parent, ComposeMappingNode child)
        {
            var entries = parent.Entries.ToDictionary(entry => entry.Key.Value, StringComparer.Ordinal);
            foreach (var entry in child.Entries)
            {
                entries[entry.Key.Value] = entries.TryGetValue(entry.Key.Value, out var previous) ? entry with
                {
                    Value = MergeExtendedField(previous.Value, entry.Value, entry.Key.Value),
                } : entry;
            }

            return child with
            {
                Entries = entries.Values.ToArray(),
            };
        }

        private static ComposeNode MergeExtendedField(ComposeNode parent, ComposeNode child, string key)
        {
            if (key is "command" or "entrypoint" or "test")
                return child;
            if (key is "environment" or "labels" or "sysctls" or "extra_hosts")
            {
                parent = AsMapping(parent, key);
                child = AsMapping(child, key);
            }

            if (parent is ComposeMappingNode left && child is ComposeMappingNode right)
                return MergeExtendedService(left, right);
            if (parent is ComposeSequenceNode first && child is ComposeSequenceNode second)
            {
                if (key is "dns" or "dns_search" or "env_file" or "tmpfs")
                {
                    return second with
                    {
                        Items = [.. first.Items, .. second.Items],
                    };
                }

                var values = new Dictionary<string, ComposeNode>(StringComparer.Ordinal);
                foreach (var item in first.Items.Concat(second.Items))
                    values[SequenceKey(item, key)] = item;
                return second with
                {
                    Items = values.Values.ToArray(),
                };
            }

            return child;
        }

        private static ComposeNode AsMapping(ComposeNode node, string field)
        {
            if (node is not ComposeSequenceNode sequence)
                return node;
            var entries = sequence.Items.OfType<ComposeScalarNode>().Select(scalar =>
            {
                var split = scalar.Value.IndexOf('=');
                if (split < 0 && field == "extra_hosts")
                    split = scalar.Value.IndexOf(':');
                var key = split < 0 ? scalar.Value : scalar.Value[..split];
                var value = split < 0 ? string.Empty : scalar.Value[(split + 1)..];
                var name = scalar with
                {
                    Value = key,
                };
                var setting = scalar with
                {
                    Value = value,
                };
                return new ComposeMappingEntry(name, setting);
            }).ToArray();
            return new ComposeMappingNode(entries, null, sequence.Span);
        }

        private static string SequenceKey(ComposeNode node, string field)
        {
            if (field is "configs" or "secrets")
            {
                var prefix = field == "secrets" ? "/run/secrets/" : "/";
                if (node is ComposeScalarNode resource)
                    return prefix + resource.Value;
                if (node is ComposeMappingNode detail)
                {
                    var target = (Field(detail, "target") as ComposeScalarNode)?.Value;
                    var source = (Field(detail, "source") as ComposeScalarNode)?.Value;
                    if (target is not null)
                        return target.StartsWith('/') ? target : prefix + target;
                    if (source is not null)
                        return prefix + source;
                }
            }

            if (field is "volumes" or "devices" && node is ComposeScalarNode scalar)
            {
                var parts = scalar.Value.Split(':');
                return parts.Length > 1 ? parts[1] : parts[0];
            }

            if (field is "volumes" or "devices" or "configs" or "secrets" && node is ComposeMappingNode mapping)
                return (Field(mapping, "target") as ComposeScalarNode)?.Value ?? (Field(mapping, "source") as ComposeScalarNode)?.Value ?? Canonical(node);
            return Canonical(node);
        }

        private static string Canonical(ComposeNode node)
            => node switch
            {
                ComposeScalarNode scalar => scalar.Value,
                ComposeSequenceNode sequence => "[" + string.Join(',', sequence.Items.Select(Canonical)) + "]",
                ComposeMappingNode mapping => "{" + string.Join(',', mapping.Entries.OrderBy(entry => entry.Key.Value, StringComparer.Ordinal).Select(entry => entry.Key.Value + ":" + Canonical(entry.Value))) + "}",
                _ => string.Empty,
            };
    }
}
