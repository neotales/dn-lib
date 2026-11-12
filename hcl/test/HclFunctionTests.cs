namespace Neotales.Hcl.Tests;

// Public parser/evaluator contract for the deliberately bounded pure function set.
public sealed class HclFunctionTests
{
    [Theory]
    [InlineData("lower(\"AbC\")", "abc")]
    [InlineData("upper(\"AbC\")", "ABC")]
    [InlineData("trimspace(\" \\ttext\\n \")", "text")]
    [InlineData("replace(\"aaaaa\", \"aa\", \"b\")", "bba")]
    [InlineData("replace(\"abc\", \"x\", \"\")", "abc")]
    [InlineData("join(\"-\", [\"a\", \"b\", \"\"])", "a-b-")]
    [InlineData("join(\"\", [])", "")]
    [InlineData("lower(upper(trimspace(\" AbC \")))", "abc")]
    [InlineData("true ? lower(\"YES\") : upper(UNKNOWN)", "yes")]
    [InlineData("false ? lower(UNKNOWN) : upper(\"yes\")", "YES")]
    public void String_calls_evaluate_in_attributes_and_interpolation(string expression, string expected)
    {
        Assert.Equal(expected, Evaluate(expression).Text);
        Assert.Equal(expected, Evaluate("\"${" + expression + "}\"").Text);
    }

    [Theory]
    [InlineData("split(\"--\", \"--a----b--\")", new[] { "", "a", "", "b", "" })]
    [InlineData("split(\",\", \"\")", new[] { "" })]
    [InlineData("split(\",\", \"abc\")", new[] { "abc" })]
    public void Split_preserves_empty_elements(string expression, string[] expected)
    {
        var result = Evaluate(expression);
        Assert.Equal("list", result.Kind);
        Assert.Equal(expected, result.Items.Select(item => item.Text));
        Assert.All(result.Items, item => Assert.Equal("string", item.Kind));
    }

    [Theory]
    [InlineData("length(\"hello\")", "5")]
    [InlineData("length(\"\")", "0")]
    [InlineData("length([true, 1, null, []])", "4")]
    [InlineData("length(split(\",\", \"a,b,c\"))", "3")]
    public void Length_returns_a_number_with_exact_decimal_interpolation(string expression, string expected)
    {
        var result = Evaluate(expression);
        Assert.Equal("number", result.Kind);
        Assert.Equal(double.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), result.Number);
        Assert.Equal(expected, Evaluate("\"${" + expression + "}\"").Text);
        Assert.True(Evaluate(expression + " == " + expected).Boolean);
    }

    [Theory]
    [InlineData("and(true, true)", true)]
    [InlineData("and(true, false)", false)]
    [InlineData("and(false, true)", false)]
    [InlineData("and(false, false)", false)]
    [InlineData("or(true, true)", true)]
    [InlineData("or(true, false)", true)]
    [InlineData("or(false, true)", true)]
    [InlineData("or(false, false)", false)]
    [InlineData("not(true)", false)]
    [InlineData("not(false)", true)]
    [InlineData("not(and(true, or(false, true)))", false)]
    public void Boolean_calls_return_booleans(string expression, bool expected)
    {
        var result = Evaluate(expression);
        Assert.Equal("bool", result.Kind);
        Assert.Equal(expected, result.Boolean);
    }

    [Fact]
    public void Calls_work_in_for_elements_keys_values_and_filters()
    {
        var list = Evaluate("[for name in [\"ONE\", \"TWO\"] : lower(name) if not(name == \"TWO\")]");
        Assert.Equal("one", Assert.Single(list.Items).Text);
        var map = Evaluate("{for name in split(\",\", \"one,two\") : upper(name) => join(\"-\", [name, name]) if and(true, name != \"two\")}");
        var entry = Assert.Single(map.Entries);
        Assert.Equal("ONE", entry.Name);
        Assert.Equal("one-one", entry.Value.Text);
    }

    [Theory]
    [InlineData("lower()", "lower")]
    [InlineData("lower(1)", "lower")]
    [InlineData("upper(\"a\", \"b\")", "upper")]
    [InlineData("upper(false)", "upper")]
    [InlineData("trimspace()", "trimspace")]
    [InlineData("trimspace(true)", "trimspace")]
    [InlineData("replace(\"a\", \"b\")", "replace")]
    [InlineData("replace(\"a\", \"\", \"b\")", "replace")]
    [InlineData("replace(\"a\", 1, \"b\")", "replace")]
    [InlineData("join(\",\", [\"a\", 1])", "join")]
    [InlineData("join(1, [])", "join")]
    [InlineData("join(\",\", \"a\")", "join")]
    [InlineData("join()", "join")]
    [InlineData("split(\"\", \"abc\")", "split")]
    [InlineData("split(\",\", [])", "split")]
    [InlineData("split(\",\")", "split")]
    [InlineData("length({ a = 1 })", "length")]
    [InlineData("length()", "length")]
    [InlineData("and(true, \"false\")", "and")]
    [InlineData("and(true)", "and")]
    [InlineData("or(1, false)", "or")]
    [InlineData("or()", "or")]
    [InlineData("not([])", "not")]
    [InlineData("not(true, false)", "not")]
    [InlineData("timestamp()", "timestamp")]
    [InlineData("true ? \"ok\" : timestamp()", "timestamp")]
    [InlineData("upper(UNKNOWN)", "unbound variable 'UNKNOWN'")]
    [InlineData("and(false, UNKNOWN)", "unbound variable 'UNKNOWN'")]
    [InlineData("or(true, UNKNOWN)", "unbound variable 'UNKNOWN'")]
    [InlineData("replace(FIRST, SECOND, THIRD)", "unbound variable 'FIRST'")]
    [InlineData("replace(\"x\", SECOND, THIRD)", "unbound variable 'SECOND'")]
    [InlineData("lower(FIRST, SECOND)", "unbound variable 'FIRST'")]
    [InlineData("replace(not(1), SECOND, THIRD)", "function 'not'")]
    [InlineData("upper([\"a\"][*])", "splat")]
    [InlineData("upper(\"a\").*", "splat")]
    public void Invalid_calls_fail_closed_and_name_the_cause(string expression, string cause)
    {
        var error = Assert.ThrowsAny<Exception>(() => Evaluate(expression));
        Assert.Contains(cause, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Calls_do_not_turn_variable_defaults_into_expressions()
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(HclParser.Parse("""
            variable "NAME" { default = lower("A") }
            """)));
        Assert.Contains("literal", error.Message, StringComparison.Ordinal);
    }

    private static HclValue Evaluate(string expression) => Assert.Single(Assert.Single(
        HclEvaluator.Evaluate(HclParser.Parse($$"""
            target "app" { value = {{expression}} }
            """)).Blocks).Attributes).Value;
}
