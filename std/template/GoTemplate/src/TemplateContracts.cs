using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Neotales.GoTemplate
{

    /// <summary>
    /// Represents an immutable, parsed template.
    /// </summary>
    public sealed class Template
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Template"/> class.
        /// </summary>
        /// <param name="source">The source the nodes were parsed from, kept so a diagnostic can quote it.</param>
        /// <param name="nodes">The node tree, in source order.</param>
        /// <param name="sourceName">The name diagnostics from this template report, or null when the caller supplied none.</param>
        internal Template(string source, IReadOnlyList<TemplateNode> nodes, string? sourceName)
        {
            this.Source = source;
            this.Nodes = nodes;
            this.SourceName = sourceName;
        }

        /// <summary>
        /// Gets the original template source.
        /// </summary>
        public string Source
        {
            get;
        }

        /// <summary>
        /// Gets the node tree. The renderer walks it in order, and the text and action nodes alternate because that is the order they appeared in the source.
        /// </summary>
        internal IReadOnlyList<TemplateNode> Nodes
        {
            get;
        }

        /// <summary>
        /// Gets the name the caller supplied through TemplateParseOptions, which every diagnostic from this template carries so a failure names the template and not only the line. Null when no name was supplied.
        /// </summary>
        internal string? SourceName
        {
            get;
        }

        /// <summary>
        /// Parses the supported Go text-template grammar without evaluating it.
        /// </summary>
        /// <param name="source">The template source.</param>
        /// <param name="options">The parse options.</param>
        /// <returns>An immutable parsed template.</returns>
        /// <exception cref="TemplateParseException">Thrown when the source is malformed.</exception>
        public static Template Parse(string source, TemplateParseOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(source);
            return TemplateParser.Parse(source, options ?? new TemplateParseOptions());
        }

        /// <summary>
        /// Renders this template against a typed root value.
        /// </summary>
        /// <param name="root">The root template value.</param>
        /// <param name="options">The render options.</param>
        /// <returns>The rendered text.</returns>
        public string Render(TemplateValue root, TemplateRenderOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(root);
            return TemplateRenderer.Render(this, root, options ?? new TemplateRenderOptions());
        }
    }

    /// <summary>
    /// Represents a template value accepted by a template renderer or template function.
    /// Scalar values and lists are immutable; maps support Go-template-compatible mutation.
    /// </summary>
    public abstract class TemplateValue
    {
        private static readonly TemplateValue nullValue = new TemplateNullValue();

        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateValue"/> class.
        /// </summary>
        private protected TemplateValue()
        {
        }

        /// <summary>Gets the template null value.</summary>
        public static TemplateValue Null => nullValue;

        /// <summary>
        /// Gets the value kind.
        /// </summary>
        public abstract TemplateValueKind Kind
        {
            get;
        }

        /// <summary>
        /// Creates an immutable string value.
        /// </summary>
        /// <param name="value">The string value.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue String(string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return new TemplateStringValue(value);
        }

        /// <summary>
        /// Creates an immutable boolean value.
        /// </summary>
        /// <param name="value">The boolean value.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue Boolean(bool value)
        {
            return new TemplateBooleanValue(value);
        }

        /// <summary>
        /// Creates an immutable numeric value.
        /// </summary>
        /// <param name="value">The numeric value.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue Number(decimal value)
        {
            return new TemplateNumberValue(value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Creates an immutable object value with a deterministic rendered representation.
        /// </summary>
        /// <param name="renderedValue">The value rendered when the object is written by a template.</param>
        /// <param name="properties">The immutable ordinal-keyed object properties.</param>
        /// <param name="methods">The optional immutable object methods callable from a template pipeline.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue Object(
            string renderedValue,
            IEnumerable<KeyValuePair<string, TemplateValue>> properties,
            IEnumerable<KeyValuePair<string, TemplateObjectMethod>>? methods = null)
        {
            ArgumentNullException.ThrowIfNull(renderedValue);
            ArgumentNullException.ThrowIfNull(properties);
            return new TemplateObjectValue(renderedValue, properties, methods);
        }

        /// <summary>
        /// Creates an immutable ordered list value.
        /// </summary>
        /// <param name="values">The ordered values.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue List(IEnumerable<TemplateValue> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return new TemplateListValue([.. values]);
        }

        /// <summary>
        /// Creates an ordinal-keyed map value.
        /// </summary>
        /// <param name="values">The map values.</param>
        /// <returns>A template value.</returns>
        public static TemplateValue Map(IEnumerable<KeyValuePair<string, TemplateValue>> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return new TemplateMapValue(values);
        }

        /// <summary>
        /// Creates an immutable ordered list from string values.
        /// </summary>
        /// <param name="values">The ordered string values.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue ListStrings(IEnumerable<string> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return List(values.Select(String));
        }

        /// <summary>
        /// Creates an immutable ordered list from boolean values.
        /// </summary>
        /// <param name="values">The ordered boolean values.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue ListBooleans(IEnumerable<bool> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return List(values.Select(Boolean));
        }

        /// <summary>
        /// Creates an immutable ordinal-keyed map from string values.
        /// </summary>
        /// <param name="values">The map string values.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue MapStrings(IEnumerable<KeyValuePair<string, string>> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return Map(values.Select(static pair => new KeyValuePair<string, TemplateValue>(pair.Key, String(pair.Value))));
        }

        /// <summary>
        /// Creates an immutable ordinal-keyed map from boolean values.
        /// </summary>
        /// <param name="values">The map boolean values.</param>
        /// <returns>An immutable template value.</returns>
        public static TemplateValue MapBooleans(IEnumerable<KeyValuePair<string, bool>> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            return Map(values.Select(static pair => new KeyValuePair<string, TemplateValue>(pair.Key, Boolean(pair.Value))));
        }

        /// <summary>
        /// Converts a JSON value into the supported immutable template data model.
        /// JSON strings become string values, numbers become numeric values, booleans become boolean values,
        /// arrays become lists, objects become ordinal-keyed maps, and JSON null becomes null.
        /// Undefined values are rejected.
        /// </summary>
        /// <param name="element">The JSON value to convert.</param>
        /// <returns>An immutable template value.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="element"/> is null or undefined.
        /// </exception>
        public static TemplateValue FromJsonElement(JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => String(element.GetString()!),
                JsonValueKind.Number => NumberRaw(element.GetRawText()),
                JsonValueKind.True => Boolean(true),
                JsonValueKind.False => Boolean(false),
                JsonValueKind.Array => List(element.EnumerateArray().Select(FromJsonElement)),
                JsonValueKind.Object => Map(element.EnumerateObject().Select(static property =>
                    new KeyValuePair<string, TemplateValue>(property.Name, FromJsonElement(property.Value)))),
                JsonValueKind.Null => Null,
                JsonValueKind.Undefined => throw UnsupportedJsonValue(element.ValueKind),
                _ => throw UnsupportedJsonValue(element.ValueKind),
            };
        }

        /// <summary>
        /// Sets an entry on a map value.
        /// This operation exists for Go-template-compatible functions such as Sprig's <c>set</c>.
        /// </summary>
        /// <param name="key">The ordinal map key to set.</param>
        /// <param name="value">The value to associate with <paramref name="key"/>.</param>
        /// <returns><see langword="true"/> when this value is a map; otherwise, <see langword="false"/>.</returns>
        public bool TrySetMapValue(string key, TemplateValue value)
        {
            ArgumentException.ThrowIfNullOrEmpty(key);
            ArgumentNullException.ThrowIfNull(value);
            if (this is TemplateMapValue mapValue)
            {
                mapValue.Set(key, value);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Removes an entry from a map value.
        /// This operation exists for Go-template-compatible functions such as Sprig's <c>unset</c>.
        /// </summary>
        /// <param name="key">The ordinal map key to remove.</param>
        /// <returns><see langword="true"/> when this value is a map; otherwise, <see langword="false"/>.</returns>
        public bool TryRemoveMapValue(string key)
        {
            ArgumentException.ThrowIfNullOrEmpty(key);
            if (this is TemplateMapValue mapValue)
            {
                mapValue.Remove(key);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Attempts to get the underlying string value.
        /// </summary>
        /// <param name="value">When this method returns <see langword="true"/>, the string value.</param>
        /// <returns><see langword="true"/> when this is a string value; otherwise, <see langword="false"/>.</returns>
        public bool TryGetString([NotNullWhen(true)] out string? value)
        {
            if (this is TemplateStringValue stringValue)
            {
                value = stringValue.Value;
                return true;
            }

            value = null;
            return false;
        }

        /// <summary>Gets a value indicating whether this is the template null value.</summary>
        public bool IsNull => this is TemplateNullValue;

        /// <summary>
        /// Attempts to get the underlying boolean value.
        /// </summary>
        /// <param name="value">When this method returns <see langword="true"/>, the boolean value.</param>
        /// <returns><see langword="true"/> when this is a boolean value; otherwise, <see langword="false"/>.</returns>
        public bool TryGetBoolean(out bool value)
        {
            if (this is TemplateBooleanValue booleanValue)
            {
                value = booleanValue.Value;
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>
        /// Attempts to get the underlying numeric value.
        /// </summary>
        /// <param name="value">When this method returns <see langword="true"/>, the numeric value.</param>
        /// <returns><see langword="true"/> when this is a numeric value; otherwise, <see langword="false"/>.</returns>
        public bool TryGetNumber(out decimal value)
        {
            if (this is TemplateNumberValue numberValue)
            {
                return decimal.TryParse(numberValue.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            }

            value = default;
            return false;
        }

        /// <summary>
        /// Attempts to get the immutable object properties.
        /// </summary>
        /// <param name="properties">When this method returns <see langword="true"/>, the object properties.</param>
        /// <returns><see langword="true"/> when this is an object value; otherwise, <see langword="false"/>.</returns>
        public bool TryGetObject([NotNullWhen(true)] out IReadOnlyDictionary<string, TemplateValue>? properties)
        {
            if (this is TemplateObjectValue objectValue)
            {
                properties = objectValue.Properties;
                return true;
            }

            properties = null;
            return false;
        }

        /// <summary>
        /// Attempts to get the immutable ordered list values.
        /// </summary>
        /// <param name="values">When this method returns <see langword="true"/>, the ordered values.</param>
        /// <returns><see langword="true"/> when this is a list value; otherwise, <see langword="false"/>.</returns>
        public bool TryGetList([NotNullWhen(true)] out IReadOnlyList<TemplateValue>? values)
        {
            if (this is TemplateListValue listValue)
            {
                values = listValue.Values;
                return true;
            }

            values = null;
            return false;
        }

        /// <summary>
        /// Attempts to get the immutable ordinal-keyed map values.
        /// </summary>
        /// <param name="values">When this method returns <see langword="true"/>, the map values.</param>
        /// <returns><see langword="true"/> when this is a map value; otherwise, <see langword="false"/>.</returns>
        public bool TryGetMap([NotNullWhen(true)] out IReadOnlyDictionary<string, TemplateValue>? values)
        {
            if (this is TemplateMapValue mapValue)
            {
                values = mapValue.Values;
                return true;
            }

            values = null;
            return false;
        }

        /// <summary>
        /// Renders this value using the deterministic template representation.
        /// </summary>
        /// <returns>The deterministic rendered value.</returns>
        public string Render()
        {
            return TemplateValueRenderer.Render(this);
        }

        /// <summary>
        /// Wraps a number's text as a value, without parsing it.
        /// </summary>
        /// <param name="value">The text the number was written as, which is what a template renders and compares.</param>
        /// <returns>The value.</returns>
        internal static TemplateValue NumberRaw(string value)
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            return new TemplateNumberValue(value);
        }

        private static ArgumentException UnsupportedJsonValue(JsonValueKind valueKind)
        {
            return new ArgumentException($"JSON {valueKind} values cannot be represented by the template data model.", nameof(valueKind));
        }
    }

    /// <summary>
    /// Defines the values supported by the V1 template data model.
    /// </summary>
    public enum TemplateValueKind
    {
        /// <summary>A null value.</summary>
        Null,

        /// <summary>
        /// A string value.
        /// </summary>
        String,

        /// <summary>
        /// A boolean value.
        /// </summary>
        Boolean,

        /// <summary>
        /// A numeric value.
        /// </summary>
        Number,

        /// <summary>
        /// An object with deterministic text and named properties.
        /// </summary>
        Object,

        /// <summary>
        /// An ordered list value.
        /// </summary>
        List,

        /// <summary>
        /// An ordinal-keyed map value.
        /// </summary>
        Map,
    }

    /// <summary>
    /// Represents a deterministic function callable from a template.
    /// </summary>
    /// <param name="invocation">The invocation arguments supplied by the renderer.</param>
    /// <returns>The value produced by the function.</returns>
    public delegate TemplateValue TemplateFunction(TemplateFunctionInvocation invocation);

    /// <summary>Represents an immutable object method callable from a template pipeline.</summary>
    /// <param name="arguments">The ordered pipeline arguments.</param>
    /// <returns>The value produced by the method.</returns>
    public delegate TemplateValue TemplateObjectMethod(IReadOnlyList<TemplateValue> arguments);

    /// <summary>
    /// Provides the values supplied to a registered template function.
    /// </summary>
    public sealed class TemplateFunctionInvocation
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateFunctionInvocation"/> class.
        /// </summary>
        /// <param name="arguments">The arguments the template passed, already evaluated.</param>
        /// <param name="renderContext">The context a compound argument is rendered in, and the budget the rendering is counted against.</param>
        internal TemplateFunctionInvocation(IReadOnlyList<TemplateValue> arguments, TemplateRenderContext renderContext)
        {
            this.Arguments = arguments;
            this.RenderContext = renderContext;
        }

        /// <summary>
        /// Gets the ordered function arguments.
        /// </summary>
        public IReadOnlyList<TemplateValue> Arguments
        {
            get;
        }

        /// <summary>
        /// Gets the active bounded rendering context for internal template integrations.
        /// </summary>
        internal TemplateRenderContext RenderContext
        {
            get;
        }

        /// <summary>
        /// Renders an argument using the active render budget. Function authors should
        /// prefer this method over <see cref="TemplateValue.Render"/> so cancellation,
        /// value nesting, and the remaining output limit are observed while a compound
        /// argument is rendered.
        /// </summary>
        /// <param name="index">The zero-based argument index.</param>
        /// <returns>The deterministic rendered argument.</returns>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown when <paramref name="index"/> does not identify an argument.
        /// </exception>
        public string RenderArgument(int index)
        {
            TemplateValue argument = this.Arguments[index];
            StringBuilder output = TemplateRenderContext.CreateBuilder();
            this.RenderContext.RenderValue(argument, output);
            return output.ToString();
        }
    }

    /// <summary>
    /// Holds an immutable set of explicitly registered template functions.
    /// </summary>
    public sealed class TemplateFunctionRegistry
    {
        private static readonly TemplateFunctionRegistry emptyRegistry =
            new(
                new ReadOnlyDictionary<string, TemplateFunction>(
                new Dictionary<string, TemplateFunction>(StringComparer.Ordinal)),
                Array.AsReadOnly(Array.Empty<string>()));

        private readonly IReadOnlyDictionary<string, TemplateFunction> functions;
        private readonly IReadOnlyCollection<string> names;

        private TemplateFunctionRegistry(IReadOnlyDictionary<string, TemplateFunction> functions, IReadOnlyCollection<string> names)
        {
            this.functions = functions;
            this.names = names;
        }

        /// <summary>
        /// Gets an empty function registry.
        /// </summary>
        public static TemplateFunctionRegistry Empty => emptyRegistry;

        /// <summary>
        /// Gets the registered function names in ordinal sort order.
        /// </summary>
        public IReadOnlyCollection<string> Names => this.names;

        /// <summary>
        /// Adds a function without replacing an existing registration.
        /// </summary>
        /// <param name="name">The template-visible function name.</param>
        /// <param name="function">The deterministic function implementation.</param>
        /// <returns>A new registry containing the registration.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="name"/> is empty or already registered.
        /// </exception>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="function"/> is <see langword="null"/>.
        /// </exception>
        public TemplateFunctionRegistry With(string name, TemplateFunction function)
        {
            ValidateFunctionName(name, nameof(name));
            ArgumentNullException.ThrowIfNull(function);

            if (this.functions.ContainsKey(name))
            {
                throw new ArgumentException($"A template function named '{name}' is already registered.", nameof(name));
            }

            return this.WithRange([new KeyValuePair<string, TemplateFunction>(name, function)]);
        }

        /// <summary>
        /// Adds functions without replacing existing registrations. This method copies the
        /// registry once, making it preferable to repeated
        /// <see cref="With(string, TemplateFunction)"/> calls when registering multiple
        /// functions.
        /// </summary>
        /// <param name="registrations">The template-visible names and implementations to add.</param>
        /// <returns>A new registry containing all registrations.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when a name is empty, already registered, or duplicated in
        /// <paramref name="registrations"/>.
        /// </exception>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="registrations"/> or a function is <see langword="null"/>.
        /// </exception>
        public TemplateFunctionRegistry WithRange(
            IEnumerable<KeyValuePair<string, TemplateFunction>> registrations)
        {
            return this.WithRangeCore(registrations, allowReservedNames: false);
        }

        /// <summary>
        /// Adds functions used by a friend assembly's internal renderer integration.
        /// Reserved names remain unavailable through public registration.
        /// </summary>
        /// <param name="registrations">The functions to register.</param>
        /// <returns>The registry containing the additional functions.</returns>
        internal TemplateFunctionRegistry WithInternalRange(
            IEnumerable<KeyValuePair<string, TemplateFunction>> registrations)
        {
            return this.WithRangeCore(registrations, allowReservedNames: true);
        }

        /// <summary>
        /// Finds a function by name, refusing the reserved prefix.
        /// </summary>
        /// <param name="name">The name the template wrote.</param>
        /// <param name="function">The function, or null when the registry has no such name.</param>
        /// <returns><see langword="true"/> when the registry has a callable function under that name.</returns>
        internal bool TryGet(string name, out TemplateFunction? function)
        {
            return this.functions.TryGetValue(name, out function);
        }

        private static void ValidateFunctionName(string? name, string parameterName, bool allowReservedNames = false)
        {
            ArgumentException.ThrowIfNullOrEmpty(name, parameterName);
            if (!allowReservedNames && name.StartsWith("__neotales_", StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "Template function names beginning with '__neotales_' are reserved for internal use.",
                    parameterName);
            }

            if (!IsCallableIdentifier(name))
            {
                throw new ArgumentException(
                    $"'{name}' is not a valid template function identifier. Names must start with an ASCII letter or underscore and contain only ASCII letters, digits, or underscores.",
                    parameterName);
            }
        }

        /// <summary>
        /// Gets the registered functions in the order they were added, so the registry can be enumerated for diagnostics and copied without reordering.
        /// </summary>
        internal IEnumerable<KeyValuePair<string, TemplateFunction>> Entries => this.functions;

        private static bool IsCallableIdentifier(string name)
        {
            if (!(char.IsAsciiLetter(name[0]) || name[0] == '_'))
            {
                return false;
            }

            foreach (char character in name.AsSpan(1))
            {
                if (!(char.IsAsciiLetterOrDigit(character) || character == '_'))
                {
                    return false;
                }
            }

            return true;
        }

        private TemplateFunctionRegistry WithRangeCore(IEnumerable<KeyValuePair<string, TemplateFunction>> registrations, bool allowReservedNames)
        {
            ArgumentNullException.ThrowIfNull(registrations);

            var copy = new Dictionary<string, TemplateFunction>(this.functions, StringComparer.Ordinal);
            foreach (KeyValuePair<string, TemplateFunction> registration in registrations)
            {
                ValidateFunctionName(registration.Key, nameof(registrations), allowReservedNames);
                ArgumentNullException.ThrowIfNull(registration.Value);

                if (!copy.TryAdd(registration.Key, registration.Value))
                {
                    throw new ArgumentException(
                        $"A template function named '{registration.Key}' is already registered.",
                        nameof(registrations));
                }
            }

            if (copy.Count == this.functions.Count)
            {
                return this;
            }

            string[] orderedNames = [.. copy.Keys.OrderBy(static name => name, StringComparer.Ordinal)];
            return new TemplateFunctionRegistry(new ReadOnlyDictionary<string, TemplateFunction>(copy), Array.AsReadOnly(orderedNames));
        }
    }

    /// <summary>
    /// Controls template parsing behavior.
    /// </summary>
    public sealed class TemplateParseOptions
    {
        /// <summary>
        /// Gets or initializes the source name used in diagnostics.
        /// </summary>
        public string? Name
        {
            get; init;
        }

        /// <summary>
        /// Gets or initializes the maximum permitted source length. The default is
        /// 1,048,576 characters.
        /// </summary>
        public int MaximumSourceLength { get; init; } = 1_048_576;

        /// <summary>
        /// Gets or initializes the maximum nested control-block depth. The default is 100.
        /// </summary>
        public int MaximumNestingDepth { get; init; } = 100;
    }

    /// <summary>
    /// Controls template rendering behavior.
    /// </summary>
    public sealed class TemplateRenderOptions
    {
        /// <summary>
        /// Gets or initializes the functions available to the template.
        /// </summary>
        public TemplateFunctionRegistry Functions { get; init; } = TemplateFunctionRegistry.Empty;

        /// <summary>
        /// Gets or initializes how a lookup of a missing map or object value is handled.
        /// The default reports a diagnostic. Use <see cref="TemplateMissingValueBehavior.Null"/>
        /// for Go-template-compatible missing values, including Sprig's <c>default</c>
        /// and <c>coalesce</c> patterns.
        /// </summary>
        public TemplateMissingValueBehavior MissingValueBehavior
        {
            get; init;
        }

        =
            TemplateMissingValueBehavior.Error;

        /// <summary>
        /// Gets or initializes the cancellation token observed during rendering.
        /// </summary>
        public CancellationToken CancellationToken
        {
            get; init;
        }

        /// <summary>
        /// Gets or initializes the maximum rendered output length. The default is
        /// 4,194,304 characters.
        /// </summary>
        public int MaximumOutputLength { get; init; } = 4_194_304;

        /// <summary>
        /// Gets or initializes the maximum number of range iterations. The default is
        /// 100,000.
        /// </summary>
        public int MaximumIterations { get; init; } = 100_000;

        /// <summary>
        /// Gets or initializes the maximum number of function calls. The default is
        /// 100,000.
        /// </summary>
        public int MaximumFunctionCalls { get; init; } = 100_000;

        /// <summary>
        /// Gets or initializes the maximum number of AST nodes, named-template
        /// expansions, and rendered values evaluated during rendering. The default
        /// is 1,000,000.
        /// </summary>
        public int MaximumNodeEvaluations { get; init; } = 1_000_000;

        /// <summary>
        /// Gets or initializes the maximum nested rendering depth. The default is 100.
        /// </summary>
        public int MaximumNestingDepth { get; init; } = 100;
    }

    /// <summary>Controls how rendering handles a missing map or object value.</summary>
    public enum TemplateMissingValueBehavior
    {
        /// <summary>Stop rendering with a missing-value diagnostic.</summary>
        Error,

        /// <summary>Evaluate the missing value as Go template's <c>nil</c>.</summary>
        Null,
    }

    /// <summary>
    /// Identifies an offset and length within template source text.
    /// </summary>
    /// <param name="Start">The zero-based source offset.</param>
    /// <param name="Length">The length of the source span.</param>
    public readonly record struct TemplateSourceSpan(int Start, int Length)
    {
        /// <summary>
        /// Gets the zero-based offset immediately after this span.
        /// </summary>
        public int End => checked(this.Start + this.Length);
    }

    /// <summary>
    /// Describes a stable template parsing or rendering failure.
    /// </summary>
    /// <param name="Code">The stable diagnostic category.</param>
    /// <param name="Message">The human-readable diagnostic message.</param>
    /// <param name="Span">The source span associated with the failure, when known.</param>
    public sealed record TemplateDiagnostic(TemplateDiagnosticCode Code, string Message, TemplateSourceSpan? Span)
    {
        /// <summary>
        /// Gets the application-supplied source name, when one was provided while parsing.
        /// </summary>
        public string? SourceName
        {
            get; init;
        }
    }

    /// <summary>
    /// Defines the stable categories used by template diagnostics.
    /// </summary>
    public enum TemplateDiagnosticCode
    {
        /// <summary>
        /// The failure has not yet been categorized.
        /// </summary>
        Unknown,

        /// <summary>
        /// The template source could not be parsed.
        /// </summary>
        ParseError,

        /// <summary>
        /// A template value could not be found.
        /// </summary>
        MissingValue,

        /// <summary>
        /// A template variable could not be found.
        /// </summary>
        MissingVariable,

        /// <summary>
        /// A named template could not be found.
        /// </summary>
        MissingTemplate,

        /// <summary>
        /// A function is not registered for the render.
        /// </summary>
        UnsupportedFunction,

        /// <summary>
        /// Rendering exceeded an explicitly configured resource limit.
        /// </summary>
        ResourceLimitExceeded,

        /// <summary>
        /// An HTML action occurs in a context outside the supported matrix.
        /// </summary>
        HtmlUnsupportedContext,

        /// <summary>
        /// HTML source does not provide one unambiguous context for an action.
        /// </summary>
        HtmlAmbiguousContext,
    }

    /// <summary>
    /// The base exception emitted by template parsing and rendering operations.
    /// </summary>
    public abstract class TemplateException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateException"/> class.
        /// </summary>
        /// <param name="diagnostic">The stable diagnostic associated with the failure.</param>
        protected TemplateException(TemplateDiagnostic diagnostic)
            : base(diagnostic.Message)
        {
            ArgumentNullException.ThrowIfNull(diagnostic);
            this.Diagnostic = diagnostic;
        }

        /// <summary>
        /// Gets the stable diagnostic associated with this failure.
        /// </summary>
        public TemplateDiagnostic Diagnostic
        {
            get;
        }
    }

    /// <summary>
    /// Represents a template parse failure.
    /// </summary>
    public sealed class TemplateParseException : TemplateException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateParseException"/> class.
        /// </summary>
        /// <param name="diagnostic">The stable parse diagnostic.</param>
        public TemplateParseException(TemplateDiagnostic diagnostic)
            : base(diagnostic)
        {
        }
    }

    /// <summary>
    /// Represents a template render failure.
    /// </summary>
    public sealed class TemplateRenderException : TemplateException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateRenderException"/> class.
        /// </summary>
        /// <param name="diagnostic">The stable render diagnostic.</param>
        public TemplateRenderException(TemplateDiagnostic diagnostic)
            : base(diagnostic)
        {
        }
    }
}
