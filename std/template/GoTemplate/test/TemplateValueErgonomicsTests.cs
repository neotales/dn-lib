using System.Text.Json;

namespace Neotales.GoTemplate.Tests
{

    public sealed class TemplateValueErgonomicsTests
    {
        [Fact]
        public void TypedAccessorsExposeValuesWithoutExposingImplementations()
        {
            TemplateValue stringValue = TemplateValue.String("neo");
            TemplateValue booleanValue = TemplateValue.Boolean(true);
            TemplateValue numberValue = TemplateValue.Number(42);
            TemplateValue objectValue = TemplateValue.Object("neo-v1", [new KeyValuePair<string, TemplateValue>("name", stringValue)]);
            TemplateValue listValue = TemplateValue.List([stringValue]);
            TemplateValue mapValue = TemplateValue.Map([new("name", stringValue)]);

            Assert.True(stringValue.TryGetString(out string? text));
            Assert.Equal("neo", text);
            Assert.False(stringValue.TryGetBoolean(out _));

            Assert.True(booleanValue.TryGetBoolean(out bool boolean));
            Assert.True(boolean);
            Assert.False(booleanValue.TryGetList(out _));

            Assert.True(numberValue.TryGetNumber(out decimal number));
            Assert.Equal(42, number);
            Assert.False(numberValue.TryGetString(out _));

            Assert.True(objectValue.TryGetObject(out IReadOnlyDictionary<string, TemplateValue>? properties));
            Assert.Equal(stringValue, properties!["name"]);
            Assert.Equal("neo-v1", objectValue.Render());

            Assert.True(listValue.TryGetList(out IReadOnlyList<TemplateValue>? list));
            Assert.Single(list!);
            Assert.False(listValue.TryGetMap(out _));

            Assert.True(mapValue.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map));
            Assert.Equal(stringValue, map!["name"]);
            Assert.False(mapValue.TryGetString(out _));
        }

        [Fact]
        public void PrimitiveAdaptersCreateImmutableDeterministicValues()
        {
            TemplateValue strings = TemplateValue.ListStrings(["one", "two"]);
            TemplateValue booleans = TemplateValue.ListBooleans([true, false]);
            TemplateValue map = TemplateValue.MapStrings(
            [
                new KeyValuePair<string, string>("z", "last"),
                new KeyValuePair<string, string>("a", "first"),
            ]);
            TemplateValue booleanMap = TemplateValue.MapBooleans(
            [new KeyValuePair<string, bool>("enabled", true)]);

            Assert.Equal("[one two]", strings.Render());
            Assert.Equal("[true false]", booleans.Render());
            Assert.Equal("map[a:first z:last]", map.Render());
            Assert.Equal("map[enabled:true]", booleanMap.Render());
        }

        [Fact]
        public void JsonAdapterUsesTheExplicitTemplateDataModel()
        {
            using JsonDocument document = JsonDocument.Parse(
                """
                {"z": 4.20, "a": [true, "neo"]}
                """);

            TemplateValue value = TemplateValue.FromJsonElement(document.RootElement);

            Assert.Equal("map[a:[true neo] z:4.20]", value.Render());
            Assert.True(value.TryGetMap(out IReadOnlyDictionary<string, TemplateValue>? map));
            Assert.True(map!["z"].TryGetNumber(out decimal number));
            Assert.Equal(4.20m, number);
        }

        [Fact]
        public void JsonAdapterSupportsNullValues()
        {
            using JsonDocument document = JsonDocument.Parse("null");
            Assert.True(TemplateValue.FromJsonElement(document.RootElement).IsNull);
        }

        [Fact]
        public void JsonAdapterRejectsUndefinedValues()
        {
            Assert.Throws<ArgumentException>(
                () => TemplateValue.FromJsonElement(default));
        }

        [Fact]
        public void BulkRegistryRegistrationRejectsDuplicatesAndCachesNames()
        {
            TemplateFunctionRegistry registry = TemplateFunctionRegistry.Empty.WithRange(
            [
                new KeyValuePair<string, TemplateFunction>("zebra", ReturnEmpty),
                new KeyValuePair<string, TemplateFunction>("alpha", ReturnEmpty),
            ]);

            Assert.Same(registry.Names, registry.Names);
            Assert.Equal(["alpha", "zebra"], registry.Names);
            Assert.Throws<ArgumentException>(() => registry.WithRange(
            [
                new KeyValuePair<string, TemplateFunction>("duplicate", ReturnEmpty),
                new KeyValuePair<string, TemplateFunction>("duplicate", ReturnEmpty),
            ]));
            Assert.Throws<ArgumentException>(() => registry.WithRange(
            [new KeyValuePair<string, TemplateFunction>("alpha", ReturnEmpty)]));
        }

        [Theory]
        [InlineData("not-valid")]
        [InlineData("1invalid")]
        [InlineData("__neotales_internal")]
        public void RegistryRejectsUncallableAndReservedFunctionNames(string name)
        {
            ArgumentException error = Assert.Throws<ArgumentException>(
                () => TemplateFunctionRegistry.Empty.With(name, ReturnEmpty));

            Assert.Equal("name", error.ParamName);
        }

        [Fact]
        public void LookupRejectsTrailingPathSeparators()
        {
            TemplateValue root = TemplateValue.Map(
            [new KeyValuePair<string, TemplateValue>("name", TemplateValue.String("neo"))]);

            Assert.Throws<TemplateRenderException>(
                () => TemplateValueOperations.Lookup(root, "name."));
        }

        private static TemplateValue ReturnEmpty(TemplateFunctionInvocation invocation)
        {
            return TemplateValue.String(string.Empty);
        }
    }
}
