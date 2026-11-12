namespace Neotales.Hcl.Tests;

// Public parser/evaluator contract for boolean precedence and lazy evaluation.
public sealed class HclBooleanOperatorTests
{
    [Theory]
    [InlineData("true && true", true)]
    [InlineData("true && false", false)]
    [InlineData("false && true", false)]
    [InlineData("false && false", false)]
    [InlineData("true || true", true)]
    [InlineData("true || false", true)]
    [InlineData("false || true", true)]
    [InlineData("false || false", false)]
    [InlineData("ENABLED && true", true)]
    [InlineData("false || ENABLED", true)]
    [InlineData("1 == 1 && 2 != 3", true)]
    [InlineData("and(true, true) && or(false, true) || not(true)", true)]
    [InlineData("false && UNKNOWN", false)]
    [InlineData("true || UNKNOWN", true)]
    [InlineData("true || false && false", true)]
    [InlineData("false && true || true", true)]
    [InlineData("true && (false ? UNKNOWN : true)", true)]
    [InlineData("(true ? false : UNKNOWN) || true", true)]
    [InlineData("true || (false && UNKNOWN)", true)]
    public void Operators_evaluate_in_attributes_and_interpolation(string expression, bool expected)
    {
        var value = Evaluate(expression);
        Assert.Equal("bool", value.Kind);
        Assert.Equal(expected, value.Boolean);
        Assert.Equal(expected ? "true" : "false", Evaluate("\"${" + expression + "}\"").Text);
    }

    [Theory]
    [InlineData("false && true ? \"yes\" : \"no\"", "no")]
    [InlineData("true || false ? \"yes\" : \"no\"", "yes")]
    [InlineData("true ? true : false && false", "true")]
    [InlineData("true ? true : false || false", "true")]
    [InlineData("false ? false : true && false", "false")]
    [InlineData("false ? false : false || true", "true")]
    public void Operators_bind_more_tightly_than_conditional(string expression, string expected)
    {
        Assert.Equal(expected, Evaluate("\"${" + expression + "}\"").Text);
    }

    [Fact]
    public void Operators_work_in_for_elements_keys_values_and_conditions()
    {
        var list = Evaluate("[for x in [true, false] : x && ENABLED || false if x || false]");
        Assert.True(Assert.Single(list.Items).Boolean);
        var map = Evaluate("{for x in [true, false] : x && true || false ? \"keep\" : \"drop\" => false || x && true if x && ENABLED || false}");
        var entry = Assert.Single(map.Entries);
        Assert.Equal("keep", entry.Name);
        Assert.True(entry.Value.Boolean);
    }

    [Theory]
    [InlineData("1 && true", "&&")]
    [InlineData("true && \"yes\"", "&&")]
    [InlineData("[] || false", "||")]
    [InlineData("false || null", "||")]
    [InlineData("true && UNKNOWN", "unbound variable")]
    [InlineData("false || UNKNOWN", "unbound variable")]
    [InlineData("false && value[*]", "splat")]
    [InlineData("true || value.*", "splat")]
    [InlineData("value[*] || true", "splat")]
    [InlineData("false && timestamp()", "timestamp")]
    [InlineData("true || timestamp()", "timestamp")]
    [InlineData("timestamp() && false", "timestamp")]
    [InlineData("false && \"${value[*]}\"", "splat")]
    [InlineData("true || \"%{ if true }x%{ endif }\"", "directive")]
    [InlineData("false && 1 < 2", "<")]
    [InlineData("true || !false", "!")]
    public void Invalid_operands_and_refused_constructs_fail_closed(string expression, string cause)
    {
        var error = Assert.ThrowsAny<Exception>(() => Evaluate(expression));
        Assert.Contains(cause, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("false && true")]
    [InlineData("true || false")]
    public void Operators_do_not_make_variable_defaults_nonliteral(string expression)
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(HclParser.Parse($$"""
            variable "VALUE" { default = {{expression}} }
            """)));
        Assert.Contains("literal", error.Message, StringComparison.Ordinal);
    }

    private static HclValue Evaluate(string expression) => Assert.Single(Assert.Single(
        HclEvaluator.Evaluate(HclParser.Parse($$"""
            variable "ENABLED" { default = true }
            target "app" { value = {{expression}} }
            """)).Blocks).Attributes).Value;
}
