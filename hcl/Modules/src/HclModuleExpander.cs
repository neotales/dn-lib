namespace Neotales.Hcl.Modules;

/// <summary>Expands <c>module</c> blocks in a parsed HCL document from caller-supplied source text.</summary>
/// <remarks>
/// A module block's <c>source</c> is a key into the supplied map, compared ordinally,
/// never a path, URL, or environment variable. Expansion replaces each module block
/// with the child's target and group blocks, prefixes every label with the module
/// name and a dot, and evaluates the child with the module's remaining attributes as
/// string overrides for the variables the child declares. References to child-local
/// targets in a group's <c>targets</c> list or a target's <c>inherits</c> list are
/// prefixed too; a reference that is not a child-local target keeps its name. A
/// group label never makes a reference look child-local, because both lists name
/// targets. Nested modules expand first against the same map. A missing source, a
/// cycle, an undeclared override, a non-string override, or a duplicate label after
/// prefixing fails closed and names what is wrong. No file, environment variable, or
/// network resource is read.
/// </remarks>
public static class HclModuleExpander
{
    private const string ModuleType = "module";
    private const string SourceAttribute = "source";

    /// <summary>Returns a new document with every module block replaced by its expanded child target and group blocks.</summary>
    /// <remarks>
    /// Child blocks are evaluated during expansion, because a module's attributes are
    /// variable overrides scoped to that child. Blocks outside a module are returned
    /// unchanged, so the result can be passed to <see cref="HclEvaluator.Evaluate(HclDocument, IReadOnlyDictionary{string, string})"/>
    /// for the caller's own variable overrides. The input documents are not mutated,
    /// and the result contains no module blocks.
    /// </remarks>
    /// <param name="document">The parsed document whose module blocks are to be expanded.</param>
    /// <param name="sources">Case-sensitive source names and the HCL text each name supplies.</param>
    /// <returns>A new document with no module blocks.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/>, <paramref name="sources"/>, or a supplied source text is <see langword="null"/>.</exception>
    /// <exception cref="HclParseException">A supplied source text is not valid HCL.</exception>
    /// <exception cref="InvalidOperationException">
    /// A module block is malformed, names a source that is not supplied, participates in
    /// a cycle, carries a non-string override or an override for a variable its child
    /// does not declare, or produces a label that already exists.
    /// </exception>
    public static HclDocument Expand(HclDocument document, IReadOnlyDictionary<string, string> sources)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sources);
        foreach (var pair in sources)
        {
            ArgumentNullException.ThrowIfNull(pair.Value);
        }

        return ExpandDocument(document, sources, []);
    }

    private static HclDocument ExpandDocument(HclDocument document, IReadOnlyDictionary<string, string> sources, List<string> chain)
    {
        var blocks = new List<HclBlock>();
        var labels = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var block in document.Blocks)
        {
            if (block.Type == ModuleType)
            {
                foreach (var expanded in ExpandModule(block, sources, chain))
                {
                    Add(blocks, labels, expanded);
                }
            }
            else
            {
                Add(blocks, labels, block);
            }
        }

        return new HclDocument(document.Attributes, blocks);
    }

    private static IReadOnlyList<HclBlock> ExpandModule(HclBlock block, IReadOnlyDictionary<string, string> sources, List<string> chain)
    {
        if (block.Labels.Count != 1 || block.Labels[0].Length == 0)
        {
            throw new InvalidOperationException("Module block labels (exactly one non-empty name is required).");
        }

        var name = block.Labels[0];
        if (name.Contains("${", StringComparison.Ordinal) || name.Contains("%{", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Module label '{name}' (a literal name is required).");
        }

        if (block.Blocks.Count != 0)
        {
            throw new InvalidOperationException($"Module '{name}' nested block '{block.Blocks[0].Type}' (nested blocks are not supported).");
        }

        string? source = null;
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var attribute in block.Attributes)
        {
            if (attribute.Name == SourceAttribute)
            {
                if (source is not null)
                {
                    throw new InvalidOperationException($"Module '{name}' duplicate attribute '{SourceAttribute}'.");
                }

                source = StringValue(attribute, name);
                continue;
            }

            if (!overrides.TryAdd(attribute.Name, StringValue(attribute, name)))
            {
                throw new InvalidOperationException($"Module '{name}' duplicate attribute '{attribute.Name}'.");
            }
        }

        if (source is null)
        {
            throw new InvalidOperationException($"Module '{name}' has no '{SourceAttribute}' attribute.");
        }

        var text = SourceText(sources, source, name);

        if (chain.Contains(source))
        {
            throw new InvalidOperationException($"Module source cycle: {DescribeCycle(chain, source)}.");
        }

        var child = HclParser.Parse(text);
        var expandedChild = ExpandDocument(child, sources, [.. chain, source]);
        HclDocument evaluated;
        try
        {
            evaluated = HclEvaluator.Evaluate(expandedChild, overrides);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"Module '{name}': {exception.Message}", exception);
        }

        // Both reference attributes name targets: inherits is resolved against the
        // target set, and a group's targets list names targets. A group label must
        // not make an entry look child-local, so only target labels are collected.
        var localTargets = evaluated.Blocks
            .Where(childBlock => childBlock.Type == "target")
            .SelectMany(childBlock => childBlock.Labels)
            .ToHashSet(StringComparer.Ordinal);
        return [.. evaluated.Blocks.Select(childBlock => Prefix(childBlock, name, localTargets))];
    }

    private static HclBlock Prefix(HclBlock block, string module, HashSet<string> localTargets)
    {
        var attributes = block.Attributes
            .Select(attribute => new HclAttribute(attribute.Name, Rewrite(block.Type, attribute, module, localTargets)))
            .ToArray();
        return new(block.Type, [.. block.Labels.Select(label => $"{module}.{label}")], attributes, block.Blocks);
    }

    private static HclValue Rewrite(string type, HclAttribute attribute, string module, HashSet<string> localTargets)
    {
        // Only the two attributes that name another target are references. An item
        // that is not a child-local target keeps its name, which is how an outer
        // target can still be named on purpose.
        bool references = (type == "group" && attribute.Name == "targets") ||
            (type == "target" && attribute.Name == "inherits");
        if (!references || attribute.Value.Kind != "list")
        {
            return attribute.Value;
        }

        return HclValue.FromList([.. attribute.Value.Items.Select(item =>
            item.Kind == "string" && localTargets.Contains(item.Text!)
                ? HclValue.FromString($"{module}.{item.Text}")
                : item)]);
    }

    private static string SourceText(IReadOnlyDictionary<string, string> sources, string source, string module)
    {
        // The contract is ordinal and case-sensitive, so the caller's comparer is
        // deliberately not consulted: a case-insensitive map must not satisfy a
        // differently cased source.
        foreach (var pair in sources)
        {
            if (string.Equals(pair.Key, source, StringComparison.Ordinal))
            {
                return pair.Value;
            }
        }

        throw new InvalidOperationException($"Module '{module}' source '{source}' is not supplied.");
    }

    private static string StringValue(HclAttribute attribute, string module)
    {
        if (attribute.Value.Kind != "string")
        {
            throw new InvalidOperationException($"Module '{module}' attribute '{attribute.Name}' (a string is required).");
        }

        return attribute.Value.Text!;
    }

    private static string DescribeCycle(List<string> chain, string source) =>
        string.Join(" -> ", chain.Skip(chain.IndexOf(source)).Append(source).Select(name => $"'{name}'"));

    private static void Add(List<HclBlock> blocks, Dictionary<string, HashSet<string>> labels, HclBlock block)
    {
        if (block.Type is "target" or "group")
        {
            if (!labels.TryGetValue(block.Type, out var names))
            {
                names = new HashSet<string>(StringComparer.Ordinal);
                labels.Add(block.Type, names);
            }

            foreach (var label in block.Labels)
            {
                if (!names.Add(label))
                {
                    throw new InvalidOperationException($"Duplicate HCL {block.Type} label '{label}' in the expanded document.");
                }
            }
        }

        blocks.Add(block);
    }
}
