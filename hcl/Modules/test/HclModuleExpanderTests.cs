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
    public void A_child_group_references_the_prefixed_child_target()
    {
        var document = Expand(
            """module "edge" { source = "child" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    target "web" { context = "." }
                    group "default" { targets = ["web"] }
                    """,
            });
        var group = Assert.Single(document.Blocks, block => block.Type == "group");
        Assert.Equal(["edge.default"], group.Labels);
        Assert.Equal(["edge.web"], Assert.Single(group.Attributes).Value.Items.Select(item => item.Text));
    }

    [Fact]
    public void A_child_target_inherits_the_prefixed_child_target_and_keeps_outer_names()
    {
        var document = Expand(
            """module "edge" { source = "child" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    target "base" { context = "." }
                    target "app" { inherits = ["base", "outer-base"] }
                    """,
            });
        var app = Assert.Single(document.Blocks, block => block.Labels[0] == "edge.app");
        var inherits = Assert.Single(app.Attributes, attribute => attribute.Name == "inherits");
        Assert.Equal(["edge.base", "outer-base"], inherits.Value.Items.Select(item => item.Text));
    }

    [Fact]
    public void A_group_label_does_not_make_an_inherits_entry_child_local()
    {
        var document = Expand(
            """module "edge" { source = "child" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    group "base" { targets = ["app"] }
                    target "app" { inherits = ["base"] }
                    """,
            });
        var app = Assert.Single(document.Blocks, block => block.Labels[0] == "edge.app");
        var inherits = Assert.Single(app.Attributes, attribute => attribute.Name == "inherits");
        Assert.Equal(["base"], inherits.Value.Items.Select(item => item.Text));
        var group = Assert.Single(document.Blocks, block => block.Labels[0] == "edge.base");
        Assert.Equal(["edge.app"], Assert.Single(group.Attributes).Value.Items.Select(item => item.Text));
    }

    [Fact]
    public void A_nested_module_rewrites_references_at_each_level()
    {
        var document = Expand(
            """module "edge" { source = "outer" }""",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["outer"] = """module "inner" { source = "leaf" }""",
                ["leaf"] = """
                    target "web" { context = "." }
                    group "default" { targets = ["web"] }
                    """,
            });
        var group = Assert.Single(document.Blocks, block => block.Type == "group");
        Assert.Equal(["edge.inner.default"], group.Labels);
        Assert.Equal(["edge.inner.web"], Assert.Single(group.Attributes).Value.Items.Select(item => item.Text));
    }

    [Fact]
    public void A_module_group_does_not_select_an_outer_target_with_the_same_name()
    {
        var document = Expand(
            """
            module "edge" { source = "child" }
            target "web" { context = "outer" }
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    target "web" { context = "inner" }
                    group "default" { targets = ["web"] }
                    """,
            });
        var group = Assert.Single(document.Blocks, block => block.Type == "group");
        Assert.Equal(["edge.web"], Assert.Single(group.Attributes).Value.Items.Select(item => item.Text));
        var outer = Assert.Single(document.Blocks, block => block.Type == "target" && block.Labels[0] == "web");
        Assert.Equal("outer", Assert.Single(outer.Attributes).Value.Text);
    }

    [Fact]
    public void A_source_is_matched_ordinally_ignoring_the_callers_comparer()
    {
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["child"] = """target "web" {}""",
        };
        var error = Assert.Throws<InvalidOperationException>(() =>
            Expand("""module "edge" { source = "CHILD" }""", sources));
        Assert.Contains("CHILD", error.Message, StringComparison.Ordinal);
        Assert.Equal(["edge.web"], Assert.Single(Expand("""module "edge" { source = "child" }""", sources).Blocks).Labels);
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
