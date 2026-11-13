namespace Neotales.Hcl;

/// <summary>A parsed HCL document containing top-level attributes and blocks.</summary>
public sealed class HclDocument
{
    /// <summary>Initializes a new instance of the <see cref="HclDocument"/> class.Creates a document from its parsed top-level members.</summary>
    /// <param name="attributes">Top-level attributes.</param>
    /// <param name="blocks">Top-level blocks.</param>
    public HclDocument(IReadOnlyList<HclAttribute> attributes, IReadOnlyList<HclBlock> blocks)
    {
        this.Attributes = attributes;
        this.Blocks = blocks;
    }

    /// <summary>Gets top-level attributes in source order.</summary>
    public IReadOnlyList<HclAttribute> Attributes
    {
        get;
    }

    /// <summary>Gets top-level blocks in source order.</summary>
    public IReadOnlyList<HclBlock> Blocks
    {
        get;
    }
}

/// <summary>A block with its labels, attributes, and nested blocks.</summary>
public sealed class HclBlock
{
    /// <summary>Initializes a new instance of the <see cref="HclBlock"/> class.Creates a block.</summary>
    /// <param name="type">Block type.</param>
    /// <param name="labels">Block labels.</param>
    /// <param name="attributes">Block attributes.</param>
    /// <param name="blocks">Nested blocks.</param>
    public HclBlock(string type, IReadOnlyList<string> labels, IReadOnlyList<HclAttribute> attributes, IReadOnlyList<HclBlock> blocks)
    {
        this.Type = type;
        this.Labels = labels;
        this.Attributes = attributes;
        this.Blocks = blocks;
    }

    /// <summary>Gets the block type.</summary>
    public string Type
    {
        get;
    }

    /// <summary>Gets block labels in source order.</summary>
    public IReadOnlyList<string> Labels
    {
        get;
    }

    /// <summary>Gets attributes in source order.</summary>
    public IReadOnlyList<HclAttribute> Attributes
    {
        get;
    }

    /// <summary>Gets nested blocks in source order.</summary>
    public IReadOnlyList<HclBlock> Blocks
    {
        get;
    }
}

/// <summary>A named attribute.</summary>
public sealed class HclAttribute
{
    /// <summary>Initializes a new instance of the <see cref="HclAttribute"/> class.Creates an attribute.</summary>
    /// <param name="name">Attribute name.</param>
    /// <param name="value">Attribute value or unevaluated expression.</param>
    public HclAttribute(string name, HclValue value)
    {
        this.Name = name;
        this.Value = value;
    }

    /// <summary>Gets the attribute name.</summary>
    public string Name
    {
        get;
    }

    /// <summary>Gets its value, which may contain unevaluated expressions.</summary>
    public HclValue Value
    {
        get;
    }
}

/// <summary>An HCL value, including collections and unevaluated expressions; string templates remain text until evaluated.</summary>
public sealed class HclValue
{
    private HclValue(string kind, string? text, double number, bool boolean)
    {
        this.Kind = kind;
        this.Text = text;
        this.Number = number;
        this.Boolean = boolean;
    }

    /// <summary>Gets the value kind: string, number, bool, null, list, map, reference, conditional, equal, not-equal, and, or, call, list-for, map-for, splat, attribute-splat, &lt;, &gt;, &lt;=, &gt;=, or !. The and/or kinds represent &amp;&amp;/|| operators, not calls. Comparison and negation kinds use their operator spelling. Splat kinds are full <c>subject[*]</c> and attribute <c>subject.*</c> projections. Expression operands remain unevaluated until evaluation.</summary>
    public string Kind
    {
        get;
    }

    /// <summary>Gets string content, preserving interpolation as text, the variable name for an unresolved reference or for-expression binding, the function name for a call, or the projected attribute name for a splat.</summary>
    public string? Text
    {
        get;
    }

    /// <summary>Gets a double approximation when <see cref="Kind"/> is number; large literals may round or overflow. Interpolation of parsed numbers uses the exact source token instead.</summary>
    public double Number
    {
        get;
    }

    /// <summary>Gets a value indicating whether gets a boolean value when <see cref="Kind"/> is bool.</summary>
    public bool Boolean
    {
        get;
    }

    /// <summary>Gets list elements, call arguments, expression operands, or the subject of a splat in source order, or an empty list for other kinds. For expressions contain collection, key (null for lists), result, and filter operands.</summary>
    public IReadOnlyList<HclValue> Items { get; private init; } = [];

    /// <summary>Gets map entries in source order, or an empty list for other kinds.</summary>
    public IReadOnlyList<HclAttribute> Entries { get; private init; } = [];

    /// <summary>Gets the exact parsed numeric lexeme, or null for programmatically created numbers. Kept separate from the approximate compatibility value so interpolation never rewrites its digits.</summary>
    internal string? NumberToken
    {
        get; private init;
    }

    /// <summary>Creates a list literal, taking a snapshot of its elements.</summary>
    /// <param name="items">The literal elements.</param>
    /// <returns>A list literal.</returns>
    public static HclValue FromList(IReadOnlyList<HclValue> items) => new("list", null, 0, false) { Items = items.ToArray() };

    /// <summary>Creates a map literal, taking a snapshot of its entries.</summary>
    /// <param name="entries">The named literal values.</param>
    /// <returns>A map literal.</returns>
    public static HclValue FromMap(IReadOnlyList<HclAttribute> entries) => new("map", null, 0, false) { Entries = entries.ToArray() };

    /// <summary>Creates a string literal.</summary>
    /// <param name="value">Literal content.</param>
    /// <returns>String literal.</returns>
    public static HclValue FromString(string value) => new("string", value, 0, false);

    /// <summary>Creates a numeric literal.</summary>
    /// <param name="value">Literal content.</param>
    /// <returns>Number literal.</returns>
    public static HclValue FromNumber(double value) => new("number", null, value, false);

    /// <summary>Creates a boolean literal.</summary>
    /// <param name="value">Literal content.</param>
    /// <returns>Boolean literal.</returns>
    public static HclValue FromBoolean(bool value) => new("bool", null, 0, value);

    /// <summary>Gets creates a null literal.</summary>
    public static HclValue Null { get; } = new("null", null, 0, false);

    /// <summary>Creates a parsed number retaining its exact source token for interpolation.</summary>
    /// <param name="token">The original numeric token.</param>
    /// <param name="number">The approximate double value exposed for compatibility.</param>
    /// <returns>A number with its source spelling preserved.</returns>
    internal static HclValue FromNumberToken(string token, double number) => new("number", null, number, false) { NumberToken = token };

    /// <summary>Creates an unresolved reference for the evaluator.</summary>
    /// <param name="name">Variable name to resolve only when evaluated.</param>
    /// <returns>An unevaluated reference.</returns>
    internal static HclValue FromReference(string name) => new("reference", name, 0, false);

    /// <summary>Creates a function call with arguments retained in source order.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="arguments">Unevaluated arguments.</param>
    /// <returns>An unevaluated call.</returns>
    internal static HclValue FromCall(string name, IReadOnlyList<HclValue> arguments) => new("call", name, 0, false) { Items = arguments.ToArray() };

    /// <summary>Creates an expression retaining its unevaluated operands.</summary>
    /// <param name="kind">Conditional, equality, or boolean operation.</param>
    /// <param name="operands">Operands in source order.</param>
    /// <returns>An unevaluated expression.</returns>
    internal static HclValue FromExpression(string kind, params HclValue[] operands) => new(kind, null, 0, false) { Items = operands };

    /// <summary>Creates an unevaluated splat projection.</summary>
    /// <param name="kind">Full splat or attribute splat.</param>
    /// <param name="subject">The value being projected.</param>
    /// <param name="attribute">The projected attribute name, or null to keep the subject list intact.</param>
    /// <returns>An unevaluated splat projection.</returns>
    internal static HclValue FromSplat(string kind, HclValue subject, string? attribute) =>
        new(kind, attribute, 0, false)
        {
            Items = [subject],
        };

    /// <summary>Creates a scoped for expression with unevaluated operands.</summary>
    /// <param name="kind">List-for or map-for.</param>
    /// <param name="name">Iteration binding name.</param>
    /// <param name="collection">Collection evaluated outside the binding scope.</param>
    /// <param name="key">Map key expression, or null for lists.</param>
    /// <param name="result">Result expression.</param>
    /// <param name="filter">Boolean filter evaluated before the key and result.</param>
    /// <returns>An unevaluated for expression.</returns>
    internal static HclValue FromFor(string kind, string name, HclValue collection, HclValue key, HclValue result, HclValue filter) =>
        new(kind, name, 0, false)
        {
            Items = [collection, key, result, filter],
        };
}

/// <summary>A syntax or unsupported-construct error with source coordinates.</summary>
public sealed class HclParseException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="HclParseException"/> class.Creates a parse error.</summary>
    /// <param name="message">Failure description.</param>
    /// <param name="line">One-based line number.</param>
    /// <param name="column">One-based column number.</param>
    public HclParseException(string message, int line, int column)
        : base($"{message} at line {line}, column {column}.")
    {
        this.Line = line;
        this.Column = column;
    }

    /// <summary>Gets the one-based line number.</summary>
    public int Line
    {
        get;
    }

    /// <summary>Gets the one-based column number.</summary>
    public int Column
    {
        get;
    }
}
