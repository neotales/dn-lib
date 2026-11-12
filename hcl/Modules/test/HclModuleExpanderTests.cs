namespace Neotales.Hcl.Modules.Tests;

// Public expansion contract: module blocks become prefixed target and group blocks,
// and every failure names what is wrong.
public sealed class HclModuleExpanderTests
{
    [Fact]
    public void A_child_target_is_renamed_with_the_module_prefix()
    {
        var document = Expand(
            """module "edge" { source = "child" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """target "web" { context = "." }""",
            });
        var target = Assert.Single(document.Blocks);
        Assert.Equal("target", target.Type);
        Assert.Equal(["edge.web"], target.Labels);
        Assert.Equal(".", Assert.Single(target.Attributes).Value.Text);
        Assert.DoesNotContain(document.Blocks, block => block.Type == "module");
    }

    [Fact]
    public void Other_attributes_override_the_child_variables()
    {
        var document = Expand(
            """
            module "edge" {
              source = "child"
              TAG = "release"
            }
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    variable "TAG" { default = "dev" }
                    target "web" { tags = ["app:${TAG}"] }
                    """,
            });
        var target = Assert.Single(document.Blocks);
        Assert.Equal(["app:release"], Assert.Single(target.Attributes).Value.Items.Select(item => item.Text));
    }

    [Fact]
    public void A_missing_source_fails_closed_and_names_it()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Expand("""module "edge" { source = "missing" }"""));
        Assert.Contains("missing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cycle_fails_closed_and_names_the_cycle()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Expand(
            """module "outer" { source = "a" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["a"] = """module "next" { source = "b" }""",
                ["b"] = """module "next" { source = "a" }""",
            }));
        Assert.Contains("cycle", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'a'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'b'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nested_module_prefixes_each_level()
    {
        var document = Expand(
            """module "edge" { source = "outer" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["outer"] = """module "inner" { source = "leaf" }""",
                ["leaf"] = """target "web" { context = "." }""",
            });
        var target = Assert.Single(document.Blocks);
        Assert.Equal(["edge.inner.web"], target.Labels);
    }

    [Fact]
    public void A_non_string_override_fails_closed_and_names_the_attribute()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Expand(
            """module "edge" { source = "child" TAG = 1 }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    variable "TAG" { default = "dev" }
                    target "web" {}
                    """,
            }));
        Assert.Contains("TAG", error.Message, StringComparison.Ordinal);
        Assert.Contains("string", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_override_for_an_undeclared_variable_fails_closed_and_names_it()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Expand(
            """module "edge" { source = "child" TAG = "release" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """target "web" {}""",
            }));
        Assert.Contains("TAG", error.Message, StringComparison.Ordinal);
        Assert.Contains("undeclared", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_duplicate_label_after_prefixing_fails_closed_and_names_it()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Expand(
            """
            module "edge" { source = "child" }
            target "edge.web" {}
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """target "web" {}""",
            }));
        Assert.Contains("edge.web", error.Message, StringComparison.Ordinal);
        Assert.Contains("duplicate", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static HclDocument Expand(string text, Dictionary<string, string>? sources = null) =>
        HclModuleExpander.Expand(
            HclParser.Parse(text),
            sources ?? new Dictionary<string, string>(StringComparer.Ordinal));
}
