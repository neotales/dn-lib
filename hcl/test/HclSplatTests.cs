namespace Neotales.Hcl.Tests;

// Public parser/evaluator contract for full subject[*] and attribute subject.*.name splats.
public sealed class HclSplatTests
{
    [Fact]
    public void Full_splat_returns_the_subject_list()
    {
        var attributes = EvaluateAll("""
            variable "NAMES" { default = ["first", "second"] }
            target "app" { projected = NAMES[*] original = NAMES }
            """);
        Assert.Equal("list", attributes[0].Value.Kind);
        Assert.Equal(["first", "second"], attributes[0].Value.Items.Select(item => item.Text));
        Assert.Same(attributes[1].Value, attributes[0].Value);
    }

    [Fact]
    public void Full_splat_of_null_is_an_empty_list()
    {
        Assert.Empty(Evaluate("null[*]").Items);
        Assert.Empty(Evaluate("null[*].name").Items);
        Assert.Empty(Evaluate("null.*.name").Items);
    }

    [Fact]
    public void Full_splat_projects_string_number_bool_and_null_attributes()
    {
        var names = Evaluate("""[{ name = "first" }, { name = "second" }][*].name""");
        Assert.Equal(["first", "second"], names.Items.Select(item => item.Text));
        var numbers = Evaluate("[{ value = 1 }, { value = 2 }][*].value");
        Assert.Equal(["number", "number"], numbers.Items.Select(item => item.Kind));
        var booleans = Evaluate("[{ value = true }, { value = false }][*].value");
        Assert.Equal([true, false], booleans.Items.Select(item => item.Boolean));
        var nulls = Evaluate("[{ value = null }][*].value");
        Assert.Equal("null", Assert.Single(nulls.Items).Kind);
    }

    [Fact]
    public void Attribute_splat_wraps_a_non_list_subject_and_projects()
    {
        Assert.Equal(["first"], Evaluate("""{ name = "first" }.*.name""").Items.Select(item => item.Text));
        Assert.Equal(["first", "second"], Evaluate("""[{ name = "first" }, { name = "second" }].*.name""").Items.Select(item => item.Text));
    }

    [Fact]
    public void Projected_numeric_tokens_stay_exact()
    {
        var value = Evaluate("[for item in [{ version = 9007199254740993 }, { version = 1.2300 }][*].version : \"${item}\"]");
        Assert.Equal(["9007199254740993", "1.2300"], value.Items.Select(item => item.Text));
    }

    [Fact]
    public void Splats_evaluate_in_every_expression_context()
    {
        var attributes = EvaluateAll("""
            variable "ROWS" { default = [{ name = "first" }, { name = "second" }] }
            target "app" {
              attribute = ROWS[*].name
              interpolation = "${length(ROWS[*])}"
              listed = [ROWS[*].name]
              mapped = { names = ROWS[*].name }
              conditional = true ? ROWS[*].name : []
              ford = [for name in ROWS[*].name : name]
              template = "%{for name in ROWS[*].name}${name}%{endfor}"
              heredoc = <<TEXT
            ${length(ROWS[*])}
            TEXT
            }
            """);
        Assert.Equal(["first", "second"], attributes[0].Value.Items.Select(item => item.Text));
        Assert.Equal("2", attributes[1].Value.Text);
        Assert.Equal(["first", "second"], Assert.Single(attributes[2].Value.Items).Items.Select(item => item.Text));
        Assert.Equal(["first", "second"], Assert.Single(attributes[3].Value.Entries).Value.Items.Select(item => item.Text));
        Assert.Equal(["first", "second"], attributes[4].Value.Items.Select(item => item.Text));
        Assert.Equal(["first", "second"], attributes[5].Value.Items.Select(item => item.Text));
        Assert.Equal("firstsecond", attributes[6].Value.Text);
        Assert.Equal("2", attributes[7].Value.Text);
    }

    [Theory]
    [InlineData("1[*]")]
    [InlineData("\"text\"[*]")]
    [InlineData("{ name = \"first\" }[*]")]
    [InlineData("[1][*].name")]
    [InlineData("[{ other = 1 }][*].name")]
    [InlineData("[{ name = [1] }][*].name")]
    [InlineData("[{ name = { nested = 1 } }][*].name")]
    public void Refused_splat_projections_fail_closed_by_name(string expression)
    {
        var error = Assert.ThrowsAny<Exception>(() => Evaluate(expression));
        Assert.Contains("splat", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("value.*")]
    [InlineData("[1].*")]
    public void A_bare_attribute_splat_fails_closed_by_name(string expression)
    {
        var error = Assert.Throws<HclParseException>(() => HclParser.Parse($"target \"app\" {{ value = {expression} }}"));
        Assert.Contains("splat", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Refused_constructs_inside_a_splat_still_name_the_construct()
    {
        var function = Assert.ThrowsAny<Exception>(() => Evaluate("timestamp()[*]"));
        Assert.Contains("timestamp", function.Message, StringComparison.Ordinal);
        var directive = Assert.ThrowsAny<Exception>(() => Evaluate("\"%{ unsupported }\"[*]"));
        Assert.Contains("directive", directive.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_module_block_still_fails_closed_by_name()
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(HclParser.Parse("module \"app\" {}")));
        Assert.Contains("module", error.Message, StringComparison.Ordinal);
    }

    private static IReadOnlyList<HclAttribute> EvaluateAll(string source) =>
        Assert.Single(HclEvaluator.Evaluate(HclParser.Parse(source)).Blocks).Attributes;

    private static HclValue Evaluate(string expression) => Assert.Single(EvaluateAll($$"""
        target "app" { value = {{expression}} }
        """)).Value;
}
