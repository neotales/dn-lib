namespace Neotales.Hcl.Tests;

// Public parser/evaluator contract: heredocs share the existing string evaluator.
public sealed class HclHeredocTests
{
    [Theory]
    [InlineData("<<TEXT\nfirst\nsecond\nTEXT", "first\nsecond")]
    [InlineData("<<TEXT\r\nfirst\r\nsecond\r\nTEXT", "first\r\nsecond")]
    [InlineData("<<TEXT\nTEXT", "")]
    [InlineData("<<TEXT\nbody\n\nTEXT", "body\n")]
    [InlineData("<<TEXT\n  TEXT\nTEXT", "  TEXT")]
    [InlineData("<<TEXT\nTEXT suffix\nTEXT", "TEXT suffix")]
    [InlineData("<<TEXT\n\\n\"quoted\" # literal\nTEXT", "\\n\"quoted\" # literal")]
    [InlineData("<<-TEXT\n    first\n  second\n x\n  TEXT", "  first\nsecond\nx")]
    [InlineData("<<-TEXT\n\tfirst\n\tTEXT", "first")]
    public void Heredoc_is_a_string_in_attributes_lists_and_maps(string expression, string expected)
    {
        var result = HclEvaluator.Evaluate(HclParser.Parse($"target \"app\" {{ attribute = {expression}\n list = [{expression}\n] map = {{ value = {expression}\n }} }}"));
        var attributes = Assert.Single(result.Blocks).Attributes;
        Assert.Equal(expected, attributes[0].Value.Text);
        Assert.Equal(expected, Assert.Single(attributes[1].Value.Items).Text);
        Assert.Equal(expected, Assert.Single(attributes[2].Value.Entries).Value.Text);
    }

    [Fact]
    public void Indented_body_uses_variables_overrides_directives_and_tilde_trim()
    {
        var result = HclEvaluator.Evaluate(HclParser.Parse("""
            variable "MODE" { default = "off" }
            target "app" {
              value = <<-TEXT
                before
                %{~if MODE == "on"~}
                  %{for name in [MODE]}${upper(name)}%{endfor}
                %{~else~}${UNKNOWN}%{~endif~}
                after
                TEXT
            }
            """), new Dictionary<string, string> { ["MODE"] = "on" });
        Assert.Equal("beforeONafter", Assert.Single(Assert.Single(result.Blocks).Attributes).Value.Text);
    }

    [Theory]
    [InlineData("<<TEXT\nbody", "heredoc")]
    [InlineData("<<TEXT\nbody\n  TEXT", "heredoc")]
    [InlineData("<<-TEXT\nbody\n TEXT suffix", "heredoc")]
    [InlineData("<<123\nbody\n123", "heredoc")]
    [InlineData("<<TEXT body\nTEXT", "heredoc")]
    [InlineData("<<TEXT\n%{if false}${value[*]}%{endif}\nTEXT", "splat")]
    [InlineData("<<-TEXT\n  %{for name in []}${value.*}%{endfor}\n  TEXT", "splat")]
    [InlineData("<<TEXT\n%{if false}${timestamp()}%{endif}\nTEXT", "timestamp")]
    [InlineData("<<TEXT\n%{if true}body\nTEXT", "if")]
    public void Malformed_or_refused_body_constructs_fail_closed_by_name(string expression, string construct)
    {
        var error = Assert.ThrowsAny<Exception>(() => HclEvaluator.Evaluate(HclParser.Parse($"target \"app\" {{ value = {expression}\n }}")));
        Assert.Contains(construct, error.Message, StringComparison.Ordinal);
    }
}
