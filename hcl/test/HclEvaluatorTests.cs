namespace Neotales.Hcl.Tests;

// Public evaluator contract, independent of Docker or process environment.
public sealed class HclEvaluatorTests
{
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
    [InlineData("target \"app\" { context = \"${upper(\"x\")}\" }", "function call")]
    [InlineData("target \"app\" { context = \"${[for x in xs : x]}\" }", "for expression")]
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
