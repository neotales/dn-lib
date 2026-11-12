using System.Text.RegularExpressions;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Caller-owned settings for merging and filtering a Compose document set.
    /// </summary>
    public sealed record ComposeResolveOptions
    {
        /// <summary>Gets remote include transport authority and retained cache storage.</summary>
        public ComposeRemoteIncludeOptions RemoteIncludes { get; init; } = new();

        /// <summary>
        /// Gets the values `${NAME}` and `${NAME:-default}` resolve against. An unset name stays in the
        /// document so the engine can decide.
        /// </summary>
        public IReadOnlyDictionary<string, string?> Environment { get; init; } = new Dictionary<string, string?>();

        /// <summary>
        /// Gets the project name that overrides the document's own `name`.
        /// </summary>
        public string? ProjectName
        {
            get; init;
        }

        /// <summary>
        /// Gets the profiles whose services are kept. Every service outside them is dropped, which is
        /// what a profile means.
        /// </summary>
        public IReadOnlySet<string> Profiles { get; init; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets the service names to keep. Every other service is dropped.
        /// </summary>
        public IReadOnlySet<string> Services { get; init; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets how an attribute this subset does not implement is reported.
        /// </summary>
        public ComposeValidationMode ValidationMode { get; init; } = ComposeValidationMode.Default;

        /// <summary>Gets treatment of unknown top-level keys. Strict is the safe default.</summary>
        public ComposeParseMode ParseMode { get; init; } = ComposeParseMode.Strict;

        /// <summary>Gets a value indicating whether enables parsing of the vetted deploy subset for explicit Swarm planning.</summary>
        public bool EnableSwarmDeploy
        {
            get; init;
        }

        /// <summary>Gets the fetched resource boundary while resolving remote source files.</summary>
        internal string? RemoteBoundary
        {
            get; init;
        }
    }

    /// <summary>
    /// A merged Compose document: the root mapping and every diagnostic found while merging it.
    /// </summary>
    /// <param name="Root">
    /// The merged top-level mapping.
    /// </param>
    /// <param name="Diagnostics">
    /// Everything found while merging, in the order it was found.
    /// </param>
    public sealed record ComposeResolvedDocument(ComposeMappingNode Root, IReadOnlyList<ComposeDiagnostic> Diagnostics);

    /// <summary>
    /// Merges parsed Compose documents, including the `include` graph, without a daemon.
    /// </summary>
    public static partial class ComposeResolver
    {

        /// <summary>
        /// Merges parsed documents, following the `include` graph, and returns the merged root with the
        /// diagnostics found on the way.
        /// </summary>
        /// <param name="documents">
        /// The documents to merge, in the order they were read.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeResolvedDocument Resolve(IEnumerable<ComposeDocument> documents, ComposeResolveOptions? options = null)
            => ResolveAsync(documents, options).GetAwaiter().GetResult();

        /// <summary>Resolves local, OCI Distribution, and git includes before typed project resolution. Git uses the binary on PATH; fetched files remain in the include cache.</summary>
        /// <param name="documents">Source documents in override order.</param>
        /// <param name="options">Environment, selection, and remote transport authority.</param>
        /// <param name="cancellationToken">Cancels transfers and terminates an in-flight git process.</param>
        /// <returns>The merged source model and diagnostics. Includes deeper than 32 levels are refused.</returns>
        public static async Task<ComposeResolvedDocument> ResolveAsync(IEnumerable<ComposeDocument> documents, ComposeResolveOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(documents);
            options ??= new ComposeResolveOptions();
            var diagnostics = new List<ComposeDiagnostic>();
            ComposeMappingNode? root = null;
            foreach (var document in documents)
            {
                diagnostics.AddRange(document.Diagnostics);
                if (document.Root is not ComposeMappingNode mapping)
                    continue;
                root = root is null ? mapping : Merge(root, mapping);
            }

            root ??= new ComposeMappingNode([], null, new("compose.yaml", 1, 1, 1, 1));
            root = (ComposeMappingNode)Interpolate(root, options.Environment, diagnostics, "$");
            root = await ExpandIncludesAsync(root, options, diagnostics, [], new ComposeRemoteIncludes(options.RemoteIncludes), cancellationToken).ConfigureAwait(false);
            root = ComposeTopLevelKeys.Apply(root, options.ParseMode);
            return new ComposeResolvedDocument(ExpandExtends(root, options, diagnostics), diagnostics);
        }

        [GeneratedRegex(@"\$\$|\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?:(?<op>:-|:\?|:\+|-|\?|\+)(?<value>[^}]*))?\}")]
        private static partial Regex Variable();

        private static async Task<ComposeMappingNode> ExpandIncludesAsync(
            ComposeMappingNode root,
            ComposeResolveOptions options,
            List<ComposeDiagnostic> diagnostics,
            HashSet<string> ancestors,
            ComposeRemoteIncludes loader,
            CancellationToken cancellationToken)
        {
            var include = root.Entries
                .LastOrDefault(entry => entry.Key.Value == "include");
            if (include is null)
                return root;

            var sourcePath = include.Key.Span.FilePath;
            var absolute = Path.GetFullPath(
                Path.IsPathRooted(sourcePath)
                    ? sourcePath
                    : Path.Combine(Directory.GetCurrentDirectory(), sourcePath));
            if (ancestors.Count >= 32 || !ancestors.Add(absolute))
            {
                diagnostics.Add(new(
                    "CP3069",
                    $"Include cycle includes '{sourcePath}'.",
                    ComposeDiagnosticSeverity.Error,
                    include.Key.Span,
                    "$.include"));
                return StripInclude(root);
            }

            var merged = StripInclude(root);
            if (include.Value is not ComposeSequenceNode list)
            {
                diagnostics.Add(new(
                    "CP3070",
                    "include must be a sequence of paths or mappings.",
                    ComposeDiagnosticSeverity.Error,
                    include.Value.Span,
                    "$.include"));
                ancestors.Remove(absolute);
                return merged;
            }

            foreach (var item in list.Items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = IncludePath(item, diagnostics);
                if (relative is null)
                    continue;
                if (relative.StartsWith("oci://", StringComparison.Ordinal) || ComposeRemoteIncludes.IsGit(relative))
                {
                    var loaded = await loader.LoadAsync(relative, cancellationToken).ConfigureAwait(false);
                    foreach (var file in loaded.files)
                    {
                        var nested = ComposeDocument.Parse(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false), file);
                        diagnostics.AddRange(nested.Diagnostics);
                        if (nested.Root is not ComposeMappingNode mapping)
                            continue;
                        var scoped = options with
                        {
                            RemoteBoundary = loaded.boundary,
                        };
                        mapping = (ComposeMappingNode)Interpolate(mapping, options.Environment, diagnostics, "$");
                        mapping = RebaseRemoteFiles(mapping, Path.GetDirectoryName(file)!, loaded.boundary);
                        var expanded = await ExpandIncludesAsync(mapping, scoped, diagnostics, ancestors, loader, cancellationToken).ConfigureAwait(false);
                        expanded = ExpandExtends(expanded, scoped, diagnostics);
                        expanded = RebaseRemoteFiles(expanded, Path.GetDirectoryName(file)!, loaded.boundary);
                        expanded = expanded with
                        {
                            Entries = expanded.Entries.Where(entry => entry.Key.Value is not ("name" or "version")).ToArray(),
                        };
                        merged = Merge(merged, expanded) with
                        {
                            Span = root.Span,
                        };
                    }

                    continue;
                }

                if (relative.Contains("://", StringComparison.Ordinal))
                {
                    diagnostics.Add(new(
                        "CP3071",
                        "This include URL is not an OCI or supported git reference.",
                        ComposeDiagnosticSeverity.Error,
                        item.Span,
                        "$.include"));
                    continue;
                }

                var directory = Path.GetDirectoryName(absolute);
                var target = Path.GetFullPath(
                    Path.IsPathRooted(relative)
                        ? relative
                        : Path.Combine(string.IsNullOrEmpty(directory) ? "." : directory, relative));
                if (options.RemoteBoundary is not null)
                    ComposeRemoteIncludes.RequireContained(target, options.RemoteBoundary);
                if (!File.Exists(target))
                {
                    diagnostics.Add(new(
                        "CP3068",
                        $"include '{relative}' was not found.",
                        ComposeDiagnosticSeverity.Error,
                        item.Span,
                        "$.include"));
                    continue;
                }

                var localDocument = ComposeDocument.Parse(await File.ReadAllTextAsync(target, cancellationToken).ConfigureAwait(false), target);
                diagnostics.AddRange(localDocument.Diagnostics);
                if (localDocument.Root is not ComposeMappingNode localMapping)
                    continue;

                localMapping = (ComposeMappingNode)Interpolate(localMapping, options.Environment, diagnostics, "$");
                if (options.RemoteBoundary is not null)
                    localMapping = RebaseRemoteFiles(localMapping, Path.GetDirectoryName(target)!, options.RemoteBoundary);
                var localExpanded = await ExpandIncludesAsync(localMapping, options, diagnostics, ancestors, loader, cancellationToken).ConfigureAwait(false);
                localExpanded = localExpanded with
                {
                    Entries = localExpanded.Entries.Where(entry => entry.Key.Value is not ("name" or "version")).ToArray(),
                };
                merged = Merge(merged, localExpanded) with
                {
                    Span = root.Span,
                };
            }

            ancestors.Remove(absolute);
            return merged;
        }

        private static string? IncludePath(ComposeNode item, List<ComposeDiagnostic> diagnostics)
        {
            if (item is ComposeScalarNode scalar)
                return scalar.Value;
            if (item is ComposeMappingNode map)
            {
                var path = map.Entries
                    .LastOrDefault(entry => entry.Key.Value == "path")
                    ?.Value as ComposeScalarNode;
                if (path is { Value.Length: > 0 })
                    return path.Value;

                diagnostics.Add(new(
                    "CP3072",
                    "include mapping requires path.",
                    ComposeDiagnosticSeverity.Error,
                    item.Span,
                    "$.include"));
                return null;
            }

            diagnostics.Add(new(
                "CP3070",
                "include must be a sequence of paths or mappings.",
                ComposeDiagnosticSeverity.Error,
                item.Span,
                "$.include"));
            return null;
        }

        private static ComposeMappingNode StripInclude(ComposeMappingNode root)
        {
            return root with
            {
                Entries = root.Entries
                    .Where(entry => entry.Key.Value != "include")
                    .ToArray(),
            };
        }

        private static ComposeMappingNode Merge(ComposeMappingNode left, ComposeMappingNode right)
        {
            var rightEntries = new Dictionary<string, ComposeMappingEntry>(StringComparer.Ordinal);
            foreach (var entry in right.Entries)
                rightEntries[entry.Key.Value] = entry;

            var leftKeys = new HashSet<string>(StringComparer.Ordinal);
            var entries = new List<ComposeMappingEntry>();
            foreach (var leftEntry in left.Entries)
            {
                leftKeys.Add(leftEntry.Key.Value);
                if (rightEntries.TryGetValue(leftEntry.Key.Value, out var rightEntry))
                {
                    entries.Add(leftEntry with
                    {
                        Value = Merge(leftEntry.Value, rightEntry.Value),
                    });
                }
                else
                {
                    entries.Add(leftEntry);
                }
            }

            entries.AddRange(right.Entries.Where(entry => !leftKeys.Contains(entry.Key.Value)));
            return new ComposeMappingNode(entries, right.Anchor, right.Span);
        }

        private static ComposeNode Merge(ComposeNode left, ComposeNode right)
            => (left, right) switch
            {
                (ComposeMappingNode leftMap, ComposeMappingNode rightMap) => Merge(leftMap, rightMap),
                (ComposeSequenceNode leftSequence, ComposeSequenceNode rightSequence) => rightSequence with { Items = [.. leftSequence.Items, .. rightSequence.Items] },
                _ => right,
            };

        private static ComposeNode Interpolate(
            ComposeNode node,
            IReadOnlyDictionary<string, string?> environment,
            List<ComposeDiagnostic> diagnostics,
            string path)
            => node switch
            {
                ComposeScalarNode scalar => scalar with { Value = Variable().Replace(scalar.Value, match => Resolve(match, environment, diagnostics, scalar.Span, path)) },
                ComposeSequenceNode sequence => sequence with { Items = sequence.Items.Select((item, index) => Interpolate(item, environment, diagnostics, $"{path}[{index}]")).ToArray() },
                ComposeMappingNode map => map with { Entries = map.Entries.Select(entry => entry with { Value = Interpolate(entry.Value, environment, diagnostics, $"{path}.{entry.Key.Value}") }).ToArray() },
                _ => node,
            };

        private static string Resolve(
            Match match,
            IReadOnlyDictionary<string, string?> environment,
            List<ComposeDiagnostic> diagnostics,
            ComposeSourceSpan span,
            string path)
        {
            if (match.Value == "$$")
                return "$";
            var value = environment.TryGetValue(match.Groups["name"].Value, out var found) ? found : null;
            var op = match.Groups["op"].Value;
            var fallback = match.Groups["value"].Value;
            var isSet = value is not null;
            var isNonEmpty = !string.IsNullOrEmpty(value);
            if ((op == ":?" && !isNonEmpty) || (op == "?" && !isSet))
            {
                diagnostics.Add(new("CP2001", fallback.Length == 0 ? $"Required variable '{match.Groups["name"].Value}' is not set." : fallback, ComposeDiagnosticSeverity.Error, span, path));
                return string.Empty;
            }

            return op switch
            {
                ":-" when !isNonEmpty => fallback,
                "-" when !isSet => fallback,
                ":+" => isNonEmpty ? fallback : string.Empty,
                "+" => isSet ? fallback : string.Empty,
                _ => value ?? string.Empty,
            };
        }
    }
}
