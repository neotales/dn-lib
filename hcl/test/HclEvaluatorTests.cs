namespace Neotales.Hcl.Tests;

// Public evaluator contract, independent of Docker or process environment.
public sealed class HclEvaluatorTests
{
    [Fact]
    public void Caller_strings_replace_defaults_and_supply_required_variables_without_expansion()
    {
        var parsed = HclParser.Parse("""
            variable "TAG" { default = "default" }
            variable "REQUIRED" {}
            variable "OMITTED" { default = "fallback" }
            target "app" { values = [TAG, REQUIRED, OMITTED] }
            """);
        var overrides = new Dictionary<string, string> { ["TAG"] = "${UNBOUND}", ["REQUIRED"] = "" };
        var evaluated = HclEvaluator.Evaluate(parsed, overrides);
        var values = Assert.Single(Assert.Single(evaluated.Blocks).Attributes).Value.Items;
        Assert.Equal(["${UNBOUND}", "", "fallback"], values.Select(value => value.Text));
        Assert.Equal("default", parsed.Blocks[0].Attributes[0].Value.Text);
        Assert.Equal(2, overrides.Count);
    }

    [Theory]
    [InlineData("variable \"TAG\" { default = \"default\" }", "tag", "undeclared variable 'tag'")]
    [InlineData("variable \"TAG\" {}", "OTHER", "undeclared variable 'OTHER'")]
    [InlineData("variable \"TAG\" { default = \"${UNKNOWN}\" }", "TAG", "default template")]
    public void Overrides_do_not_hide_invalid_declarations(string input, string name, string construct)
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(
            HclParser.Parse(input), new Dictionary<string, string> { [name] = "value" }));
        Assert.Contains(construct, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("==")]
    [InlineData("!=")]
    public void Numeric_comparisons_reject_string_overrides_without_rounding(string operation)
    {
        var document = HclParser.Parse($$"""
            variable "NUMBER" { default = 9007199254740993 }
            variable "EXPECTED" { default = 9007199254740993 }
            target "app" { value = NUMBER {{operation}} EXPECTED }
            """);
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(
            document, new Dictionary<string, string> { ["NUMBER"] = "9007199254740993" }));
        Assert.Contains("type mismatch", error.Message, StringComparison.Ordinal);
        Assert.Contains("string", error.Message, StringComparison.Ordinal);
        Assert.Contains("number", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Default_only_calls_preserve_mixed_scalar_equality_behavior()
    {
        var parsed = HclParser.Parse("""
            target "app" { values = ["1" == 1, true != "true"] }
            """);
        foreach (var evaluated in new[] { HclEvaluator.Evaluate(parsed), HclEvaluator.Evaluate(parsed, new Dictionary<string, string>()) })
        {
            var values = Assert.Single(Assert.Single(evaluated.Blocks).Attributes).Value.Items;
            Assert.False(values[0].Boolean);
            Assert.True(values[1].Boolean);
        }
    }

    [Fact]
    public void For_filters_compare_numeric_tokens_exactly_and_accept_a_boolean_variable()
    {
        var evaluated = HclEvaluator.Evaluate(HclParser.Parse("""
            variable "ENABLED" { default = true }
            variable "NAMES" { default = { first = "for", second = "if" } }
            target "app" {
              exact = [for number in [9007199254740993, 9007199254740992, 1.2300] : "${number}" if number != 9007199254740992]
              names = [for name in NAMES : name if ENABLED]
              keywords = ["for", { "for" = "value" }]
              filtered = {for name in ["keep", "drop"] : "same" => name if name == "keep"}
            }
            """));
        var attributes = Assert.Single(evaluated.Blocks).Attributes;
        Assert.Equal(["9007199254740993", "1.2300"], attributes[0].Value.Items.Select(item => item.Text));
        Assert.Equal(["for", "if"], attributes[1].Value.Items.Select(item => item.Text));
        Assert.Equal("for", attributes[2].Value.Items[0].Text);
        Assert.Equal("keep", Assert.Single(attributes[3].Value.Entries).Value.Text);
    }

    [Fact]
    public void For_values_nest_in_collections_and_shadow_without_mutating_outer_bindings()
    {
        var parsed = HclParser.Parse("""
            variable "name" { default = [9007199254740993, 1.2300] }
            target "app" {
              values = [{ nested = [for name in name : {
                exact = "${name}"
                inner = [for name in [true, false] : name ? "yes" : "no" if name]
              }] }]
              original = name
              map = {for name in ["a", "b"] : name == "a" ? "first" : "second" => [name]}
            }
            """);
        var attributes = Assert.Single(HclEvaluator.Evaluate(parsed).Blocks).Attributes;
        var nested = attributes[0].Value.Items[0].Entries[0].Value.Items;
        Assert.Equal(["9007199254740993", "1.2300"], nested.Select(item => item.Entries[0].Value.Text));
        Assert.All(nested, item => Assert.Equal("yes", Assert.Single(item.Entries[1].Value.Items).Text));
        Assert.Equal("list", attributes[1].Value.Kind);
        Assert.Equal(["first", "second"], attributes[2].Value.Entries.Select(entry => entry.Name));
        Assert.Equal("list-for", parsed.Blocks[1].Attributes[0].Value.Items[0].Entries[0].Value.Kind);
    }

    [Theory]
    [InlineData("[for x in [] : UNKNOWN]", "list", 0)]
    [InlineData("[for x in [false] : UNKNOWN if x]", "list", 0)]
    [InlineData("{for x in [false] : UNKNOWN => UNKNOWN if x}", "map", 0)]
    [InlineData("false ? [for x in UNKNOWN : x] : []", "list", 0)]
    [InlineData("[for x in [true] : x ? \"yes\" : UNKNOWN]", "list", 1)]
    [InlineData("[for x in [true] : \"${x ? \"yes\" : UNKNOWN}\"]", "list", 1)]
    public void For_resolves_names_only_when_an_iteration_evaluates_them(string expression, string kind, int count)
    {
        var evaluated = HclEvaluator.Evaluate(HclParser.Parse($$"""
            target "app" { value = {{expression}} }
            """));
        var value = Assert.Single(Assert.Single(evaluated.Blocks).Attributes).Value;
        Assert.Equal(kind, value.Kind);
        Assert.Equal(count, kind == "map" ? value.Entries.Count : value.Items.Count);
    }

    [Theory]
    [InlineData("[for x in [true] : UNKNOWN]", "unbound variable")]
    [InlineData("[for x in [true] : \"${UNKNOWN}\"]", "unbound variable")]
    [InlineData("[for x in 1 : x]", "for collection")]
    [InlineData("[for x in [true] : x if 1]", "boolean")]
    [InlineData("{for x in [true] : x => x}", "map key")]
    [InlineData("[for x in [] : \"${x[*]}\"]", "splat")]
    [InlineData("[for x in [] : \"%{ if true }x%{ endif }\"]", "directive")]
    [InlineData("[for x in [] : \"${unsupported_function(x)}\"]", "unsupported_function")]
    public void For_evaluation_failures_still_fail_closed(string expression, string construct)
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(HclParser.Parse($$"""
            target "app" { value = {{expression}} }
            """)));
        Assert.Contains(construct, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void Rejects_non_finite_programmatic_numbers_without_source_tokens(double number)
    {
        var document = NumericDefaultDocument(number);
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(document));
        Assert.Contains("non-finite number", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Finite_programmatic_numbers_still_interpolate_without_source_tokens()
    {
        var evaluated = HclEvaluator.Evaluate(NumericDefaultDocument(2.5));
        Assert.Equal("2.5", Assert.Single(Assert.Single(evaluated.Blocks).Attributes).Value.Text);
    }

    [Fact]
    public void Evaluates_forward_references_and_does_not_mutate_the_parser_document()
    {
        var parsed = HclParser.Parse("""
            target "app" { tags = ["prefix${TAG}suffix", "${COUNT}-${ENABLED}"] args = { VERSION = "${TAG}" } }
            variable "TAG" { default = "v1" }
            variable "COUNT" { default = 2 }
            variable "ENABLED" { default = true }
            """);
        var evaluated = HclEvaluator.Evaluate(parsed);
        var target = Assert.Single(evaluated.Blocks);
        Assert.Equal("prefixv1suffix", target.Attributes[0].Value.Items[0].Text);
        Assert.Equal("2-true", target.Attributes[0].Value.Items[1].Text);
        Assert.Equal("v1", target.Attributes[1].Value.Entries[0].Value.Text);
        Assert.Equal("prefix${TAG}suffix", parsed.Blocks[0].Attributes[0].Value.Items[0].Text);
    }

    [Theory]
    [InlineData("variable \"TAG\" {}", "default")]
    [InlineData("target \"app\" { context = \"${UNKNOWN}\" }", "unbound variable")]
    [InlineData("variable \"TAG\" { default = \"${OTHER}\" }", "default template")]
    [InlineData("variable \"TAG\" { default = \"%{ if true }x%{ endif }\" }", "template")]
    [InlineData("target \"app\" { context = \"${unsupported_function(\"x\")}\" }", "unsupported_function")]
    [InlineData("target \"app\" { context = \"${[for x in xs : x]}\" }", "unbound variable")]
    [InlineData("variable \"TAG\" { default = [] } target \"app\" { context = \"${TAG}\" }", "non-scalar")]
    [InlineData("TAG = \"override\"", "external variable overrides")]
    public void Rejects_unsupported_evaluation(string input, string construct)
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(HclParser.Parse(input)));
        Assert.Contains(construct, error.Message, StringComparison.Ordinal);
    }

    private static HclDocument NumericDefaultDocument(double number) => new([], [
        new HclBlock("variable", ["NUMBER"], [new HclAttribute("default", HclValue.FromNumber(number))], []),
        new HclBlock("target", ["app"], [new HclAttribute("context", HclValue.FromString("${NUMBER}"))], []),
    ]);
}
