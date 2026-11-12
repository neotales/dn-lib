using System.Text;
using System.Text.Json;

using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Neotales.Docker.Compose
{

    /// <summary>
    /// A location in a Compose source file, one-based, as a diagnostic and an editor both read it.
    /// </summary>
    /// <param name="FilePath">
    /// The document the location is in, as the caller named it.
    /// </param>
    /// <param name="StartLine">
    /// The one-based line the value starts on.
    /// </param>
    /// <param name="StartColumn">
    /// The one-based column the value starts at.
    /// </param>
    /// <param name="EndLine">
    /// The one-based line the value ends on.
    /// </param>
    /// <param name="EndColumn">
    /// The one-based column just past the value.
    /// </param>
    public readonly record struct ComposeSourceSpan(string FilePath, long StartLine, long StartColumn, long EndLine, long EndColumn);

    /// <summary>
    /// How serious a diagnostic is. Only an error stops a document from resolving.
    /// </summary>
    public enum ComposeDiagnosticSeverity
    {
        /// <summary>
        /// The document is usable; something was dropped or assumed.
        /// </summary>
        Warning,

        /// <summary>
        /// The document is not usable as written.
        /// </summary>
        Error,
    }

    /// <summary>
    /// One problem found while parsing or resolving, carrying the code a caller matches on and the
    /// span to underline.
    /// </summary>
    /// <param name="Code">
    /// A stable code such as `CP3001`, which a caller matches on rather than parsing the message.
    /// </param>
    /// <param name="Message">
    /// What is wrong, in one sentence, with no fix applied for the caller.
    /// </param>
    /// <param name="Severity">
    /// How serious the problem is.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    /// <param name="Path">
    /// The JSON path of the attribute, as a dotted path such as `$.services.web.ports`.
    /// </param>
    public sealed record ComposeDiagnostic(
        string Code,
        string Message,
        ComposeDiagnosticSeverity Severity,
        ComposeSourceSpan Span,
        string Path);

    /// <summary>
    /// A node in the lossless Compose syntax tree. Nothing here interprets the node; interpretation
    /// belongs to the project resolver.
    /// </summary>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public abstract record ComposeNode(ComposeSourceSpan Span);

    /// <summary>
    /// A scalar value, with the anchor it was written against if it declared one.
    /// </summary>
    /// <param name="Value">
    /// The scalar text, before any interpolation or environment expansion.
    /// </param>
    /// <param name="Anchor">
    /// The anchor the node was written against, or null when it declared none.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeScalarNode(string Value, string? Anchor, ComposeSourceSpan Span) : ComposeNode(Span)
    {
        /// <summary>Gets a value indicating whether the original YAML scalar was unquoted, for typed publication.</summary>
        internal bool Plain
        {
            get; init;
        }
    }

    /// <summary>
    /// A YAML alias, kept as an alias so a document round-trips unchanged.
    /// </summary>
    /// <param name="Alias">
    /// The anchor name the alias refers to.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeAliasNode(string Alias, ComposeSourceSpan Span) : ComposeNode(Span);

    /// <summary>
    /// A sequence, with the anchor it was written against if it declared one.
    /// </summary>
    /// <param name="Items">
    /// The sequence items, in document order.
    /// </param>
    /// <param name="Anchor">
    /// The anchor the node was written against, or null when it declared none.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeSequenceNode(IReadOnlyList<ComposeNode> Items, string? Anchor, ComposeSourceSpan Span) : ComposeNode(Span);

    /// <summary>
    /// One key and its value, in document order.
    /// </summary>
    /// <param name="Key">
    /// The key node, which is always a scalar.
    /// </param>
    /// <param name="Value">
    /// The value node, which may itself be a mapping or a sequence.
    /// </param>
    public sealed record ComposeMappingEntry(ComposeScalarNode Key, ComposeNode Value);

    /// <summary>
    /// A mapping, with the anchor it was written against if it declared one.
    /// </summary>
    /// <param name="Entries">
    /// The entries, in document order, so a document round-trips unchanged.
    /// </param>
    /// <param name="Anchor">
    /// The anchor the node was written against, or null when it declared none.
    /// </param>
    /// <param name="Span">
    /// Where in the document the value was written.
    /// </param>
    public sealed record ComposeMappingNode(IReadOnlyList<ComposeMappingEntry> Entries, string? Anchor, ComposeSourceSpan Span) : ComposeNode(Span);

    /// <summary>
    /// Caller-owned text transformation that runs before Compose YAML parsing.
    /// </summary>
    /// <param name="source">
    /// The document, node or file the operation reads.
    /// </param>
    /// <param name="filePath">
    /// The path the text came from, used for diagnostics and never resolved against the file
    /// system.
    /// </param>
    /// <returns>
    /// The requested value.
    /// </returns>
    public delegate string ComposeDocumentPreprocessor(string source, string filePath);

    /// <summary>Controls treatment of unknown top-level keys while parsing Compose.</summary>
    public enum ComposeParseMode
    {
        /// <summary>Preserve unknown keys so project resolution can diagnose them.</summary>
        Strict,

        /// <summary>Remove unknown top-level keys while preserving extension fields.</summary>
        Ignore,
    }

    /// <summary>Controls parsing a Compose document without granting implicit process or file access.</summary>
    public sealed record ComposeDocumentParseOptions
    {
        /// <summary>Gets treatment of unknown top-level keys.</summary>
        public ComposeParseMode ParseMode { get; init; } = ComposeParseMode.Strict;

        /// <summary>Gets optional deterministic text transformation invoked before YAML parsing.</summary>
        public ComposeDocumentPreprocessor? Preprocessor
        {
            get; init;
        }
    }

    /// <summary>Lossless, daemon-free Compose YAML syntax document.</summary>
    public sealed record ComposeDocument(
        ComposeNode? Root,
        IReadOnlyList<ComposeDiagnostic> Diagnostics,
        IReadOnlyDictionary<string, ComposeNode> Extensions)
    {

        /// <summary>
        /// Parses Compose YAML into a syntax tree. It reads no file, starts no process and contacts no
        /// daemon.
        /// </summary>
        /// <param name="yaml">
        /// The document text to parse.
        /// </param>
        /// <param name="filePath">
        /// The path the text came from, used for diagnostics and never resolved against the file
        /// system.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeDocument Parse(
            string yaml,
            string filePath = "compose.yaml",
            ComposeDocumentParseOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(yaml);
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            if (options?.Preprocessor is { } preprocessor)
            {
                try
                {
                    yaml = preprocessor(yaml, filePath)
                        ?? throw new DockerConfigurationException(
                            "Compose document preprocessor returned null.");
                }
                catch (Exception)
                {
                    return Invalid("CP1003", "Compose document preprocessing failed.", filePath);
                }
            }

            try
            {
                var stream = new YamlStream();
                using var reader = new StringReader(yaml);
                stream.Load(reader);
                if (stream.Documents.Count != 1 || stream.Documents[0].RootNode is not YamlMappingNode root)
                    return Invalid("CP1002", "A Compose document must contain exactly one top-level mapping.", filePath);
                var node = (ComposeMappingNode)Convert(root, filePath);
                node = ComposeTopLevelKeys.Apply(node, options?.ParseMode ?? ComposeParseMode.Strict);
                var extensions = node.Entries.Where(entry => entry.Key.Value.StartsWith("x-", StringComparison.Ordinal)).ToDictionary(entry => entry.Key.Value, entry => entry.Value, StringComparer.Ordinal);
                return new ComposeDocument(node, [], extensions);
            }
            catch (YamlException exception)
            {
                var span = Span(filePath, exception.Start, exception.End);
                return new ComposeDocument(null, [new("CP1001", exception.Message, ComposeDiagnosticSeverity.Error, span, "$")], new Dictionary<string, ComposeNode>());
            }
        }

        /// <summary>Renders this source document as YAML.</summary>
        /// <returns>The YAML text.</returns>
        public string ToYaml()
        {
            var builder = new StringBuilder();
            WriteYaml(builder, this.RequireRoot(), 0, sequenceItem: false);
            return builder.ToString();
        }

        /// <summary>Renders this source document as JSON.</summary>
        /// <returns>The JSON text.</returns>
        public string ToJson()
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
                WriteJson(writer, this.RequireRoot());
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        /// <summary>Writes this source document as YAML.</summary>
        /// <param name="path">The target path.</param>
        public void WriteYaml(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            File.WriteAllText(path, this.ToYaml());
        }

        /// <summary>Writes this source document as JSON.</summary>
        /// <param name="path">The target path.</param>
        public void WriteJson(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            File.WriteAllText(path, this.ToJson());
        }

        private static ComposeDocument Invalid(string code, string message, string path)
            => new(null, [new(code, message, ComposeDiagnosticSeverity.Error, new(path, 1, 1, 1, 1), "$")], new Dictionary<string, ComposeNode>());

        private static ComposeNode Convert(YamlNode node, string path)
            => node switch
            {
                YamlScalarNode scalar => new ComposeScalarNode(scalar.Value ?? string.Empty, Anchor(scalar), Span(path, scalar.Start, scalar.End)) { Plain = scalar.Style == ScalarStyle.Plain },
                YamlSequenceNode sequence => new ComposeSequenceNode(
                    sequence.Children.Select(child => Convert(child, path)).ToArray(),
                    Anchor(sequence),
                    Span(path, sequence.Start, sequence.End)),
                YamlMappingNode mapping => new ComposeMappingNode(
                    mapping.Children.Select(pair => new ComposeMappingEntry((ComposeScalarNode)Convert(pair.Key, path), Convert(pair.Value, path))).ToArray(),
                    Anchor(mapping),
                    Span(path, mapping.Start, mapping.End)),
                _ => throw new DockerConfigurationException(
                    $"Unsupported YAML node '{node.NodeType}'."),
            };

        private static void WriteYaml(
            StringBuilder builder,
            ComposeNode node,
            int depth,
            bool sequenceItem)
        {
            if (node is ComposeScalarNode scalar)
            {
                if (!sequenceItem)
                    Indent(builder, depth);
                WriteYamlScalar(builder, scalar.Value, scalar.Anchor);
                builder.Append('\n');
                return;
            }

            if (node is ComposeAliasNode alias)
            {
                if (!sequenceItem)
                    Indent(builder, depth);
                builder.Append('*').Append(alias.Alias).Append('\n');
                return;
            }

            if (node is ComposeSequenceNode sequence)
            {
                foreach (var item in sequence.Items)
                {
                    Indent(builder, depth);
                    builder.Append("- ");
                    if (item is ComposeScalarNode itemScalar)
                    {
                        WriteYamlScalar(builder, itemScalar.Value, itemScalar.Anchor);
                        builder.Append('\n');
                        continue;
                    }

                    if (item is ComposeAliasNode itemAlias)
                    {
                        builder.Append('*').Append(itemAlias.Alias).Append('\n');
                        continue;
                    }

                    builder.Append(AnchorPrefix(item)).Append('\n');
                    WriteYaml(builder, item, depth + 1, sequenceItem: true);
                }

                return;
            }

            var mapping = (ComposeMappingNode)node;
            foreach (var entry in mapping.Entries)
            {
                Indent(builder, depth);
                builder.Append(EscapeKey(entry.Key.Value));
                if (entry.Value is ComposeScalarNode valueScalar)
                {
                    builder.Append(": ");
                    WriteYamlScalar(builder, valueScalar.Value, valueScalar.Anchor);
                    builder.Append('\n');
                    continue;
                }

                if (entry.Value is ComposeMappingNode { Entries.Count: 0 })
                {
                    builder.Append(": {}\n");
                    continue;
                }

                if (entry.Value is ComposeSequenceNode { Items.Count: 0 })
                {
                    builder.Append(": []\n");
                    continue;
                }

                if (entry.Value is ComposeAliasNode valueAlias)
                {
                    builder.Append(": *").Append(valueAlias.Alias).Append('\n');
                    continue;
                }

                builder.Append(':').Append(AnchorPrefix(entry.Value)).Append('\n');
                WriteYaml(builder, entry.Value, depth + 1, sequenceItem: false);
            }
        }

        private static void WriteYamlScalar(StringBuilder builder, string value, string? anchor)
        {
            if (!string.IsNullOrWhiteSpace(anchor))
                builder.Append('&').Append(anchor).Append(' ');
            builder.Append('"');
            foreach (var item in value)
            {
                if (item is '"' or '\\')
                    builder.Append('\\');
                builder.Append(item);
            }

            builder.Append('"');
        }

        private static string AnchorPrefix(ComposeNode node)
        {
            var anchor = node switch
            {
                ComposeSequenceNode sequence => sequence.Anchor,
                ComposeMappingNode mapping => mapping.Anchor,
                _ => null,
            };
            return string.IsNullOrWhiteSpace(anchor) ? string.Empty : " &" + anchor;
        }

        private static string EscapeKey(string key)
            => key.All(item => char.IsLetterOrDigit(item) || item is '_' or '-' or '.')
                ? key
                : '"' + key.Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("\"", "\\\"", StringComparison.Ordinal) + '"';

        private static void WriteJson(Utf8JsonWriter writer, ComposeNode node)
        {
            if (node is ComposeScalarNode scalar)
            {
                writer.WriteStringValue(scalar.Value);
                return;
            }

            if (node is ComposeAliasNode alias)
            {
                writer.WriteStringValue('*' + alias.Alias);
                return;
            }

            if (node is ComposeSequenceNode sequence)
            {
                writer.WriteStartArray();
                foreach (var item in sequence.Items)
                    WriteJson(writer, item);
                writer.WriteEndArray();
                return;
            }

            var mapping = (ComposeMappingNode)node;
            writer.WriteStartObject();
            foreach (var entry in mapping.Entries)
            {
                writer.WritePropertyName(entry.Key.Value);
                WriteJson(writer, entry.Value);
            }

            writer.WriteEndObject();
        }

        private static void Indent(StringBuilder builder, int depth)
            => builder.Append(' ', depth * 2);

        private ComposeNode RequireRoot()
        {
            if (this.Root is not null)
                return this.Root;
            throw new DockerConfigurationException(
                "A Compose document with no root node cannot be rendered.");
        }

        private static ComposeSourceSpan Span(string path, Mark start, Mark end)
            => new(path, start.Line + 1, start.Column + 1, end.Line + 1, end.Column + 1);

        private static string? Anchor(YamlNode node)
            => node.Anchor.IsEmpty ? null : node.Anchor.Value;
    }

    /// <summary>
    /// The top-level keys the Compose specification defines, and what happens to the ones it does
    /// not.
    /// </summary>
    internal static class ComposeTopLevelKeys
    {

        /// <summary>
        /// Gets the top-level keys the Compose specification defines, so an unknown one is a diagnostic
        /// rather than a silent pass.
        /// </summary>
        internal static readonly HashSet<string> Known = new(StringComparer.Ordinal)
        {
            "name", "version", "services", "networks", "volumes", "configs", "secrets",
            "include", "models",
        };

        /// <summary>
        /// Applies the parse mode to a parsed document's top level, keeping the `x-` extension fields
        /// either way.
        /// </summary>
        /// <param name="root">
        /// The top-level mapping the values are read from.
        /// </param>
        /// <param name="mode">
        /// The read or write mode a volume is mounted with.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        internal static ComposeMappingNode Apply(
            ComposeMappingNode root,
            ComposeParseMode mode)
        {
            if (mode == ComposeParseMode.Strict)
                return root;

            return root with
            {
                Entries = root.Entries
                    .Where(entry =>
                        Known.Contains(entry.Key.Value)
                        || entry.Key.Value.StartsWith("x-", StringComparison.Ordinal))
                    .ToArray(),
            };
        }
    }
}
