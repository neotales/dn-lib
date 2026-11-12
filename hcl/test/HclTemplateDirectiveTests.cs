namespace Neotales.Hcl.Tests;

// Public parser/evaluator contract: syntax is checked independently of lazy values.
public sealed class HclTemplateDirectiveTests
{
    [Theory]
    [InlineData("%{if true}taken%{endif}", "taken")]
    [InlineData("%{if false}taken%{endif}", "")]
    [InlineData("%{if true}taken%{else}other%{endif}", "taken")]
    [InlineData("%{if false}${UNKNOWN}%{else}other%{endif}", "other")]
    [InlineData("%{if true}taken%{else}${UNKNOWN}%{endif}", "taken")]
    [InlineData("%{for name in [\"a\", \"b\"]}${upper(name)}%{endfor}", "AB")]
    [InlineData("before \n %{~if true~} \n taken \n %{~endif~} \n after", "beforetakenafter")]
    [InlineData("%{for name in []}${UNKNOWN}%{endfor}", "")]
    [InlineData("%{for name in { a = \"x\", b = \"y\" }}${name}%{endfor}", "xy")]
    [InlineData("%{for name in [\"a\", \"b\"]}%{if name == \"a\"}${name}%{else}%{for name in [\"c\"]}${name}%{endfor}${name}%{endif}%{endfor}", "acb")]
    [InlineData("${\"%{if true}nested%{endif}\"}", "nested")]
    public void Supported_directives_render_selected_text(string template, string expected)
    {
        Assert.Equal(expected, Evaluate(template));
    }

    [Fact]
    public void Directive_expressions_use_existing_grammar_and_caller_overrides()
    {
        var document = HclParser.Parse("""
            variable "MODE" { default = "off" }
            target "app" {
              value = "%{if MODE == "on" && (false || not(false))}%{for name in split(",", upper(MODE))}${name}%{endfor}%{else}off%{endif}"
            }
            """);
        var result = HclEvaluator.Evaluate(document, new Dictionary<string, string> { ["MODE"] = "on" });
        Assert.Equal("ON", Assert.Single(Assert.Single(result.Blocks).Attributes).Value.Text);
    }

    [Theory]
    [InlineData("%{if true}taken", "if")]
    [InlineData("%{if true", "if")]
    [InlineData("%{for name in []", "for")]
    [InlineData("%{for name in []}body", "for")]
    [InlineData("%{if true}taken%{else}other", "if")]
    [InlineData("%{if false}${value[*]}%{endif}", "splat")]
    [InlineData("%{if true}taken%{else}${value.*}%{endif}", "splat")]
    [InlineData("%{for name in []}${value[*]}%{endfor}", "splat")]
    [InlineData("%{if false}${timestamp()}%{endif}", "timestamp")]
    [InlineData("%{for name in []}${timestamp()}%{endfor}", "timestamp")]
    [InlineData("%{if true}${UNKNOWN}%{endif}", "unbound variable")]
    [InlineData("%{for name in [\"a\"]}${name}%{endfor}${name}", "unbound variable")]
    [InlineData("%{if 1}taken%{endif}", "boolean")]
    [InlineData("%{for name in true}body%{endfor}", "collection")]
    [InlineData("%{else}other", "else")]
    [InlineData("%{if true}taken%{endfor}", "if")]
    [InlineData("%{~}", "directive")]
    public void Invalid_or_refused_constructs_fail_closed_by_name(string template, string construct)
    {
        var error = Assert.ThrowsAny<Exception>(() => Evaluate(template));
        Assert.Contains(construct, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void For_binding_shadows_only_its_body()
    {
        Assert.Equal("innerouter", Evaluate("%{for name in [\"inner\"]}${name}%{endfor}${name}", "variable \"name\" { default = \"outer\" }"));
    }

    private static string Evaluate(string template, string declarations = "")
    {
        // Newlines are represented by quoted-string escapes, not heredocs.
        string source = declarations + "target \"app\" { value = \"" + template.Replace("\n", "\\n", StringComparison.Ordinal) + "\" }";
        return Assert.Single(Assert.Single(HclEvaluator.Evaluate(HclParser.Parse(source)).Blocks).Attributes).Value.Text!;
    }
}
