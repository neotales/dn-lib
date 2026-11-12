namespace Neotales.Hcl.Tests;

// Public parser/evaluator contract, including every shared expression context.
public sealed class HclComparisonTests
{
    [Theory]
    [InlineData("1 < 2", true)]
    [InlineData("2 < 1", false)]
    [InlineData("2 > 1", true)]
    [InlineData("1 > 2", false)]
    [InlineData("2 <= 2", true)]
    [InlineData("2 <= 1", false)]
    [InlineData("2 >= 2", true)]
    [InlineData("1 >= 2", false)]
    [InlineData("!true", false)]
    [InlineData("!false", true)]
    [InlineData("!!true", true)]
    [InlineData("!false && true", true)]
    [InlineData("1 < 2 && true", true)]
    [InlineData("1 < 2 == true", true)]
    [InlineData("false && 1 < 2", false)]
    [InlineData("true || !false", true)]
    [InlineData("length([1, 2]) > 1", true)]
    [InlineData("!not(true)", true)]
    [InlineData("9007199254740993 < 9007199254740994", true)]
    [InlineData("9007199254740993 < 9007199254740993", false)]
    [InlineData("1.2300 <= 1.23", true)]
    [InlineData("-1.2301 < -1.23", true)]
    [InlineData("-0.00 >= 0", true)]
    [InlineData("0.0000000000000000000000000000000001 > 0", true)]
    public void Operators_evaluate_in_all_expression_contexts(string expression, bool expected)
    {
        Assert.Equal(expected, Evaluate(expression).Boolean);
        Assert.Equal(expected ? "true" : "false", Evaluate("\"${" + expression + "}\"").Text);
        Assert.Equal(expected ? "yes" : "no", Evaluate(expression + " ? \"yes\" : \"no\"").Text);
        Assert.Equal(expected ? 1 : 0, Evaluate("[for x in [1] : x if " + expression + "]").Items.Count);
        Assert.Equal(expected ? "yes" : "no", Evaluate("\"%{ if " + expression + " }yes%{ else }no%{ endif }\"").Text);
    }

    [Fact]
    public void Four_hundred_digit_integers_compare_without_rounding()
    {
        string smaller = new('9', 400);
        string larger = new('1', 400);
        larger += "0";
        Assert.True(Evaluate(smaller + " < " + larger).Boolean);
        Assert.False(Evaluate(smaller + " > " + smaller).Boolean);
        Assert.True(Evaluate("-" + larger + " < -" + smaller).Boolean);
        Assert.True(Evaluate(smaller[..^1] + "8 < " + smaller).Boolean);
    }

    [Theory]
    [InlineData("\"1\" < 2", "<")]
    [InlineData("true > 1", ">")]
    [InlineData("[] <= 1", "<=")]
    [InlineData("1 >= null", ">=")]
    [InlineData("!1", "!")]
    [InlineData("!\"true\"", "!")]
    [InlineData("!null", "!")]
    [InlineData("false && value[*] < 2", "splat")]
    [InlineData("!value.*", "splat")]
    public void Invalid_operands_and_splats_fail_closed_with_the_cause(string expression, string cause)
    {
        var error = Assert.ThrowsAny<Exception>(() => Evaluate(expression));
        Assert.Contains(cause, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1 < 2")]
    [InlineData("!true")]
    public void Operators_remain_nonliteral_in_variable_defaults(string expression)
    {
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(
            HclParser.Parse("variable \"VALUE\" { default = " + expression + " }")));
        Assert.Contains("literal", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Numbers_without_exact_tokens_fail_closed()
    {
        var parsed = HclParser.Parse("variable \"VALUE\" { default = 1 } target \"app\" { value = VALUE < 2 }");
        var variable = new HclBlock("variable", ["VALUE"], [new HclAttribute("default", HclValue.FromNumber(1))], []);
        var document = new HclDocument([], [variable, parsed.Blocks[1]]);
        var error = Assert.Throws<InvalidOperationException>(() => HclEvaluator.Evaluate(document));
        Assert.Contains("<", error.Message, StringComparison.Ordinal);
    }

    private static HclValue Evaluate(string expression) => Assert.Single(Assert.Single(
        HclEvaluator.Evaluate(HclParser.Parse("target \"app\" { value = " + expression + " }")).Blocks).Attributes).Value;
}
