namespace Neotales.Hcl.Tests;

using Neotales.Hcl;

public sealed class HclParserTests
{
    [Fact]
    public void ParsesBakeBlocksAndAttributes()
    {
        var doc = HclParser.Parse("variable \"TAG\" { default = \"${TAG}\" } group \"default\" { description = \"group\" } target \"app\" { context = \".\" }");
        Assert.Equal(new[] { "variable", "group", "target" }, doc.Blocks.Select(b => b.Type));
        Assert.Equal("TAG", doc.Blocks[0].Labels[0]);
        Assert.Equal("default", doc.Blocks[0].Attributes[0].Name);
    }

    [Fact]
    public void IgnoresCommentsAndPreservesNestedBlocks()
    {
        var doc = HclParser.Parse("# line\n/* block */ task { // inline\n nested { value = true } }");
        Assert.Single(doc.Blocks[0].Blocks);
    }

    [Theory]
    [InlineData("x = [for item in values : item]", "for expression")]
    [InlineData("x = value.*", "splat expression")]
    public void RejectsUnsupportedConstructs(string input, string construct)
    {
        var error = Assert.Throws<HclParseException>(() => HclParser.Parse(input));
        Assert.Contains(construct, error.Message);
    }

    [Fact]
    public void RejectsTruncatedBlock()
    {
        Assert.Throws<HclParseException>(() => HclParser.Parse("target \"x\" { value = true"));
    }

    [Fact]
    public void KeepsInterpolationUnevaluated()
    {
        var value = HclParser.Parse("x = \"${TAG}\"").Attributes[0].Value;
        Assert.Equal("${TAG}", value.Text);
    }
}
