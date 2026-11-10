using System.Collections.ObjectModel;

namespace Neotales.GoTemplate
{

    /// <summary>
    /// Renders a value to text, the one place the default text form of a value is decided.
    /// </summary>
    internal static class TemplateValueRenderer
    {
        /// <summary>
        /// Renders a value to the text a template writes for it.
        /// </summary>
        /// <param name="value">The value to render.</param>
        /// <returns>The text.</returns>
        internal static string Render(TemplateValue value)
        {
            ArgumentNullException.ThrowIfNull(value);
            var output = new System.Text.StringBuilder();
            RenderTo(value, output, budget: null);
            return output.ToString();
        }

        /// <summary>
        /// Appends a value's text to a buffer.
        /// </summary>
        /// <param name="value">The value to render.</param>
        /// <param name="output">The buffer to append to.</param>
        /// <param name="budget">The budget to count the rendering against, or null to render without a limit.</param>
        /// <exception cref="TemplateRenderException">Thrown when the budget's depth or work limit is reached.</exception>
        internal static void RenderTo(TemplateValue value, System.Text.StringBuilder output, RenderBudget? budget)
        {
            RenderToCore(value, output, budget, temporaryOutputLength: null);
        }

        /// <summary>
        /// Appends a value's text to a buffer, at a depth the caller is already at.
        /// </summary>
        /// <param name="value">The value to render.</param>
        /// <param name="output">The buffer to append to.</param>
        /// <param name="budget">The budget to count the rendering against.</param>
        /// <param name="temporaryOutputLength">The output the caller has already written and may still discard, which is not charged again.</param>
        /// <exception cref="TemplateRenderException">Thrown when the budget's depth or work limit is reached.</exception>
        internal static void RenderTo(
            TemplateValue value,
            System.Text.StringBuilder output,
            RenderBudget budget,
            int temporaryOutputLength)
        {
            RenderToCore(value, output, budget, temporaryOutputLength);
        }

        private static void RenderToCore(
            TemplateValue value,
            System.Text.StringBuilder output,
            RenderBudget? budget,
            int? temporaryOutputLength)
        {
            ArgumentNullException.ThrowIfNull(value);
            ArgumentNullException.ThrowIfNull(output);

            var pending = new Stack<ValueRenderItem>();
            pending.Push(new ValueRenderItem(value));
            while (pending.Count > 0)
            {
                ValueRenderItem item = pending.Pop();
                if (item.ListValues is not null)
                {
                    RenderNextListValue(item, pending, output, budget, temporaryOutputLength);
                    continue;
                }

                if (item.MapEntries is not null)
                {
                    RenderNextMapEntry(item, pending, output, budget, temporaryOutputLength);
                    continue;
                }

                if (item.Text is not null)
                {
                    Append(output, item.Text, budget, temporaryOutputLength);
                    continue;
                }

                if (item.ExitDepth)
                {
                    budget?.ExitDepth();
                    continue;
                }

                TemplateValue current = item.Value!;
                budget?.ObserveValue();
                switch (current)
                {
                    case TemplateNullValue:
                        Append(
                            output,
                            item.IsCompoundValue ? "<nil>" : "<no value>",
                            budget,
                            temporaryOutputLength);
                        break;
                    case TemplateStringValue stringValue:
                        Append(output, stringValue.Value, budget, temporaryOutputLength);
                        break;
                    case TemplateBooleanValue booleanValue:
                        Append(output, booleanValue.Value ? "true" : "false", budget, temporaryOutputLength);
                        break;
                    case TemplateNumberValue numberValue:
                        Append(output, numberValue.Value, budget, temporaryOutputLength);
                        break;
                    case TemplateObjectValue objectValue:
                        Append(output, objectValue.RenderedValue, budget, temporaryOutputLength);
                        break;
                    case TemplateListValue listValue:
                        RenderList(listValue.Values, pending, output, budget, temporaryOutputLength);
                        break;
                    case TemplateMapValue mapValue:
                        RenderMap(mapValue.Values, pending, output, budget, temporaryOutputLength);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(value));
                }
            }
        }

        private static void RenderList(
            IReadOnlyList<TemplateValue> values,
            Stack<ValueRenderItem> pending,
            System.Text.StringBuilder output,
            RenderBudget? budget,
            int? temporaryOutputLength)
        {
            budget?.EnterDepth();
            Append(output, "[", budget, temporaryOutputLength);
            pending.Push(ValueRenderItem.Exit());
            pending.Push(ValueRenderItem.TextValue("]"));
            if (values.Count > 0)
            {
                pending.Push(ValueRenderItem.List(values, 0));
            }
        }

        private static void RenderNextListValue(
            ValueRenderItem item,
            Stack<ValueRenderItem> pending,
            System.Text.StringBuilder output,
            RenderBudget? budget,
            int? temporaryOutputLength)
        {
            IReadOnlyList<TemplateValue> values = item.ListValues!;
            if (item.Index > 0)
            {
                Append(output, " ", budget, temporaryOutputLength);
            }

            if (item.Index + 1 < values.Count)
            {
                pending.Push(ValueRenderItem.List(values, item.Index + 1));
            }

            pending.Push(new ValueRenderItem(values[item.Index], isCompoundValue: true));
        }

        private static void RenderMap(
            IReadOnlyDictionary<string, TemplateValue> values,
            Stack<ValueRenderItem> pending,
            System.Text.StringBuilder output,
            RenderBudget? budget,
            int? temporaryOutputLength)
        {
            budget?.EnterDepth();
            Append(output, "map[", budget, temporaryOutputLength);
            pending.Push(ValueRenderItem.Exit());
            pending.Push(ValueRenderItem.TextValue("]"));
            pending.Push(ValueRenderItem.Map(values.GetEnumerator(), hasPreviousEntry: false));
        }

        private static void RenderNextMapEntry(
            ValueRenderItem item,
            Stack<ValueRenderItem> pending,
            System.Text.StringBuilder output,
            RenderBudget? budget,
            int? temporaryOutputLength)
        {
            IEnumerator<KeyValuePair<string, TemplateValue>> entries = item.MapEntries!;
            if (!entries.MoveNext())
            {
                entries.Dispose();
                return;
            }

            if (item.HasPreviousMapEntry)
            {
                Append(output, " ", budget, temporaryOutputLength);
            }

            KeyValuePair<string, TemplateValue> pair = entries.Current;
            pending.Push(ValueRenderItem.Map(entries, hasPreviousEntry: true));
            pending.Push(new ValueRenderItem(pair.Value, isCompoundValue: true));
            pending.Push(ValueRenderItem.TextValue(":"));
            pending.Push(ValueRenderItem.TextValue(pair.Key));
        }

        private static void Append(
            System.Text.StringBuilder output,
            string value,
            RenderBudget? budget,
            int? temporaryOutputLength)
        {
            if (budget is null)
            {
                output.Append(value);
                return;
            }

            if (temporaryOutputLength.HasValue)
            {
                budget.AppendTemporary(output, value);
                return;
            }

            budget.Append(output, value);
        }

        private readonly struct ValueRenderItem
        {
            internal ValueRenderItem(TemplateValue value, bool isCompoundValue = false)
            {
                this.Value = value;
                this.IsCompoundValue = isCompoundValue;
            }

            private ValueRenderItem(string text)
            {
                this.Text = text;
            }

            private ValueRenderItem(bool exitDepth)
            {
                this.ExitDepth = exitDepth;
            }

            private ValueRenderItem(IReadOnlyList<TemplateValue> listValues, int index)
            {
                this.ListValues = listValues;
                this.Index = index;
            }

            private ValueRenderItem(IEnumerator<KeyValuePair<string, TemplateValue>> mapEntries, bool hasPreviousMapEntry)
            {
                this.MapEntries = mapEntries;
                this.HasPreviousMapEntry = hasPreviousMapEntry;
            }

            internal TemplateValue? Value
            {
                get;
            }

            internal string? Text
            {
                get;
            }

            internal bool ExitDepth
            {
                get;
            }

            internal bool IsCompoundValue
            {
                get;
            }

            internal IReadOnlyList<TemplateValue>? ListValues
            {
                get;
            }

            internal int Index
            {
                get;
            }

            internal IEnumerator<KeyValuePair<string, TemplateValue>>? MapEntries
            {
                get;
            }

            internal bool HasPreviousMapEntry
            {
                get;
            }

            internal static ValueRenderItem Exit()
            {
                return new ValueRenderItem(exitDepth: true);
            }

            internal static ValueRenderItem TextValue(string value)
            {
                return new ValueRenderItem(value);
            }

            internal static ValueRenderItem List(IReadOnlyList<TemplateValue> values, int index)
            {
                return new ValueRenderItem(values, index);
            }

            internal static ValueRenderItem Map(IEnumerator<KeyValuePair<string, TemplateValue>> entries, bool hasPreviousEntry)
            {
                return new ValueRenderItem(entries, hasPreviousEntry);
            }
        }
    }

    /// <summary>
    /// The value operations a Go template relies on: truthiness, and looking a field or an index out of a value.
    /// </summary>
    internal static class TemplateValueOperations
    {
        /// <summary>
        /// Reports whether a value is true in a template's sense.
        /// </summary>
        /// <param name="value">The value to test.</param>
        /// <returns><see langword="false"/> for false, zero, an empty string, an empty collection and null; <see langword="true"/> for everything else.</returns>
        internal static bool IsTruthy(TemplateValue value)
        {
            return value switch
            {
                TemplateNullValue => false,
                TemplateStringValue stringValue => stringValue.Value.Length > 0,
                TemplateBooleanValue booleanValue => booleanValue.Value,
                TemplateNumberValue numberValue => !NumberIsZero(numberValue.Value),
                TemplateObjectValue => true,
                TemplateListValue listValue => listValue.Values.Count > 0,
                TemplateMapValue mapValue => mapValue.Values.Count > 0,
                _ => throw new ArgumentOutOfRangeException(nameof(value)),
            };
        }

        /// <summary>
        /// Looks a field or an index out of a value.
        /// </summary>
        /// <param name="value">The value to look in.</param>
        /// <param name="path">The field name or the index, as written in the template.</param>
        /// <param name="missingValueIsNull">Whether a path that names nothing returns the null value rather than failing.</param>
        /// <returns>The value found.</returns>
        /// <exception cref="TemplateRenderException">Thrown when the path names nothing and the caller asked for a failure.</exception>
        internal static TemplateValue Lookup(TemplateValue value, string path, bool missingValueIsNull = false)
        {
            ArgumentNullException.ThrowIfNull(value);
            ArgumentNullException.ThrowIfNull(path);

            if (path.Length == 0)
            {
                return value;
            }

            TemplateValue current = value;
            var segmentStart = 0;
            while (segmentStart < path.Length)
            {
                int separator = path.IndexOf('.', segmentStart);
                int segmentLength = separator < 0 ? path.Length - segmentStart : separator - segmentStart;
                if (segmentLength == 0)
                {
                    throw MissingValue(path);
                }

                string segment = path.Substring(segmentStart, segmentLength);
                IReadOnlyDictionary<string, TemplateValue>? properties = current switch
                {
                    TemplateMapValue mapValue => mapValue.Values,
                    TemplateObjectValue objectValue => objectValue.Properties,
                    _ => null,
                };
                if (properties is null || !properties.TryGetValue(segment, out TemplateValue? next))
                {
                    return missingValueIsNull ? TemplateValue.Null : throw MissingValue(path);
                }

                current = next;
                if (separator < 0)
                {
                    break;
                }

                segmentStart = separator + 1;
                if (segmentStart == path.Length)
                {
                    throw MissingValue(path);
                }
            }

            return current;
        }

        private static bool NumberIsZero(string value)
        {
            return !decimal.TryParse(
                value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out decimal number) || number != 0;
        }

        private static TemplateRenderException MissingValue(string path)
        {
            return new TemplateRenderException(
                new TemplateDiagnostic(TemplateDiagnosticCode.MissingValue, $"missing template value: .{path}", null));
        }
    }

    /// <summary>
    /// The null value. There is one instance of it, because null has no state and comparing two nulls is the same comparison.
    /// </summary>
    internal sealed class TemplateNullValue : TemplateValue
    {
        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.Null;
    }

    /// <summary>
    /// A string value. Strings are immutable and interned by value, so two strings with the same text are the same value and a template cannot observe the difference.
    /// </summary>
    internal sealed class TemplateStringValue : TemplateValue
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateStringValue"/> class.
        /// </summary>
        /// <param name="value">The text.</param>
        internal TemplateStringValue(string value)
        {
            this.Value = value;
        }

        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.String;

        /// <summary>
        /// Gets the text. It is never null: a string value holds a string, and the null value is a different type.
        /// </summary>
        internal string Value
        {
            get;
        }
    }

    /// <summary>
    /// A boolean value. There are two instances of it, because a boolean has no other state.
    /// </summary>
    internal sealed class TemplateBooleanValue : TemplateValue
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateBooleanValue"/> class.
        /// </summary>
        /// <param name="value">The boolean.</param>
        internal TemplateBooleanValue(bool value)
        {
            this.Value = value;
        }

        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.Boolean;

        /// <summary>
        /// Gets a value indicating whether the value is <see langword="true"/>.
        /// </summary>
        internal bool Value
        {
            get;
        }
    }

    /// <summary>
    /// A number value. The value is the text the number was written as, not a parsed numeric type, because Go templates treat a number as text and the digits a caller wrote are the digits they get back.
    /// </summary>
    internal sealed class TemplateNumberValue : TemplateValue
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateNumberValue"/> class.
        /// </summary>
        /// <param name="value">The text the number was written as.</param>
        internal TemplateNumberValue(string value)
        {
            this.Value = value;
        }

        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.Number;

        /// <summary>
        /// Gets the text the number was written as.
        /// </summary>
        internal string Value
        {
            get;
        }
    }

    /// <summary>
    /// An object value: a rendered text and named properties. It exists so a function can return a value that renders deterministically and still answers field lookups, and it is the only value with methods.
    /// </summary>
    internal sealed class TemplateObjectValue : TemplateValue
    {
        private readonly IReadOnlyDictionary<string, TemplateValue> properties;
        private readonly IReadOnlyDictionary<string, TemplateObjectMethod> methods;

        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateObjectValue"/> class.
        /// </summary>
        /// <param name="renderedValue">The text the object renders as.</param>
        /// <param name="properties">The named properties a field lookup can reach.</param>
        /// <param name="methods">The methods a pipeline can call, or null for an object with none.</param>
        internal TemplateObjectValue(
            string renderedValue,
            IEnumerable<KeyValuePair<string, TemplateValue>> properties,
            IEnumerable<KeyValuePair<string, TemplateObjectMethod>>? methods)
        {
            this.RenderedValue = renderedValue;
            var orderedProperties = new SortedDictionary<string, TemplateValue>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, TemplateValue> property in properties)
            {
                ArgumentException.ThrowIfNullOrEmpty(property.Key);
                ArgumentNullException.ThrowIfNull(property.Value);
                orderedProperties.Add(property.Key, property.Value);
            }

            this.properties = new ReadOnlyDictionary<string, TemplateValue>(orderedProperties);
            this.methods = methods?.ToDictionary(StringComparer.Ordinal)
                ?? new Dictionary<string, TemplateObjectMethod>(StringComparer.Ordinal);
        }

        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.Object;

        /// <summary>
        /// Gets the text the object renders as, which is fixed at construction and is not derived from the properties. A function that returns an object chooses what it renders as.
        /// </summary>
        internal string RenderedValue
        {
            get;
        }

        /// <summary>
        /// Gets the object's named properties, by name.
        /// </summary>
        internal IReadOnlyDictionary<string, TemplateValue> Properties => this.properties;

        /// <summary>
        /// Gets the object's methods, which a template may call through the pipeline. The set is fixed at construction, because a template that could gain a method mid render would be a template whose output depends on evaluation order.
        /// </summary>
        internal IReadOnlyDictionary<string, TemplateObjectMethod> Methods => this.methods;
    }

    /// <summary>
    /// A list value. A list is immutable, so the same list rendered twice gives the same text and a range over it cannot be disturbed by another render.
    /// </summary>
    internal sealed class TemplateListValue : TemplateValue
    {
        private readonly IReadOnlyList<TemplateValue> values;

        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateListValue"/> class.
        /// </summary>
        /// <param name="values">The elements, in order.</param>
        internal TemplateListValue(TemplateValue[] values)
        {
            ArgumentNullException.ThrowIfNull(values);
            if (values.Any(static value => value is null))
            {
                throw new ArgumentException("A template list cannot contain null values.", nameof(values));
            }

            this.values = Array.AsReadOnly(values);
        }

        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.List;

        /// <summary>
        /// Gets the elements, in order.
        /// </summary>
        internal IReadOnlyList<TemplateValue> Values => this.values;
    }

    /// <summary>
    /// A map value. Unlike the other values a map is mutable, because Go templates have a set action and a map that refused it would not be the Go template language. The mutation is why a map must not be shared between concurrent renders.
    /// </summary>
    internal sealed class TemplateMapValue : TemplateValue
    {
        private readonly SortedDictionary<string, TemplateValue> entries = new(StringComparer.Ordinal);

        private readonly IReadOnlyDictionary<string, TemplateValue> values;

        /// <summary>
        /// Initializes a new instance of the <see cref="TemplateMapValue"/> class.
        /// </summary>
        /// <param name="values">The entries, in the order they were given.</param>
        internal TemplateMapValue(IEnumerable<KeyValuePair<string, TemplateValue>> values)
        {
            foreach (KeyValuePair<string, TemplateValue> pair in values)
            {
                ArgumentException.ThrowIfNullOrEmpty(pair.Key);
                ArgumentNullException.ThrowIfNull(pair.Value);
                this.entries.Add(pair.Key, pair.Value);
            }

            this.values = new ReadOnlyDictionary<string, TemplateValue>(this.entries);
        }

        /// <inheritdoc/>
        public override TemplateValueKind Kind => TemplateValueKind.Map;

        /// <summary>
        /// Sets a key, adding it or replacing what it held.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <param name="value">The value to bind.</param>
        internal void Set(string key, TemplateValue value) => this.entries[key] = value;

        /// <summary>
        /// Removes a key.
        /// </summary>
        /// <param name="key">The key to remove.</param>
        internal void Remove(string key) => this.entries.Remove(key);

        /// <summary>
        /// Gets the entries, as a snapshot. The snapshot is a copy so a caller enumerating the map cannot see a later mutation part way through.
        /// </summary>
        internal IReadOnlyDictionary<string, TemplateValue> Values => this.values;
    }
}
