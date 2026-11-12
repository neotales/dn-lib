using System.Text.Json;

namespace Neotales.Docker.Bake.Tests;

// Public parser contract: plans must agree across the two document formats.
public sealed class BakeHclTests
{
    [Fact]
    public void Hcl_matches_json_with_variables_groups_and_inheritance()
    {
        var actual = BakePlanParser.Parse("""
            variable "TAG" { default = "v1" }
            target "base" {
              context = "."
              dockerfile = "Dockerfile"
              args = { KEEP = "yes", VERSION = "${TAG}" }
              platforms = ["linux/amd64", "linux/arm64"]
              target = "release"
              no-cache = true
              pull = false
            }
            target "app" {
              inherits = ["base"]
              tags = ["app:${TAG}-release"]
              args = { VERSION = "prefix${TAG}suffix" }
            }
            group "default" { targets = ["app"] }
            """);
        var expected = BakePlanParser.Parse("""
            {"target":{
              "base":{"context":".","dockerfile":"Dockerfile","args":{"KEEP":"yes","VERSION":"v1"},
                "platforms":["linux/amd64","linux/arm64"],"target":"release","no-cache":true,"pull":false},
              "app":{"inherits":["base"],"tags":["app:v1-release"],"args":{"VERSION":"prefixv1suffix"}}
            },"group":{"default":{"targets":["app"]}}}
            """);
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
    }

    [Theory]
    [InlineData("target \"app\" { tags = [\"${UNKNOWN}\"] }", "unbound variable")]
    [InlineData("variable \"TAG\" {}", "default")]
    [InlineData("target \"app\" { tags = [for x in xs : x] }", "for expression")]
    [InlineData("target \"app\" { tags = xs[*] }", "splat")]
    [InlineData("target \"app\" { context = upper(\"x\") }", "function call")]
    [InlineData("target \"app\" { context = true ? \"a\" : \"b\" }", "conditional")]
    [InlineData("target \"app\" { context = \"%{ if true }x%{ endif }\" }", "directive")]
    [InlineData("target \"app\" { context = <<EOF\nx\nEOF\n }", "heredoc")]
    [InlineData("module \"app\" {}", "module")]
    [InlineData("variable \"TAG\" { default = \"x\" override = \"y\" }", "override")]
    [InlineData("target \"app\" { output = [\"type=docker\"] }", "output")]
    [InlineData("target \"app\" { context = \"${upper(TAG)}\" }", "function call")]
    [InlineData("target \"app\" { context = \"${true ? TAG : OTHER}\" }", "conditional")]
    [InlineData("target \"app\" { context = \"${xs[*]}\" }", "splat")]
    [InlineData("target \"app\" { context = \"\\q\" }", "string escape")]
    [InlineData("target \"app\" { context = \"${upper(\"x\")}\" }", "function call")]
    [InlineData("target \"app\" { args = {for x in xs : x => x} }", "for expression")]
    [InlineData("target \"app\" { tags = [true] }", "tags")]
    [InlineData("target \"app\" { args = { VERSION = 1 } }", "args")]
    [InlineData("target \"app\" { context = \".\" nested {} }", "nested block")]
    [InlineData("target \"app\" { context = \".\" context = \"other\" }", "duplicate")]
    [InlineData("target \"app\" {} target \"app\" {}", "duplicate")]
    [InlineData("target \"app\" { args = { A = \"one\", A = \"two\" } }", "duplicate")]
    [InlineData("variable \"TAG\" { default = \"${upper(\"x\")}\" }", "function call")]
    [InlineData("target \"app\" { context = \"%{ for x in [\"a\"] }${x}%{ endfor }\" }", "directive")]
    public void Unsupported_hcl_names_the_construct(string input, string construct)
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(input));
        Assert.Contains(construct, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("waits on", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("target \"a\" { inherits = [\"missing\"] }", "{\"target\":{\"a\":{\"inherits\":[\"missing\"]}}}")]
    [InlineData("target \"a\" { inherits = [\"b\"] } target \"b\" { inherits = [\"a\"] }", "{\"target\":{\"a\":{\"inherits\":[\"b\"]},\"b\":{\"inherits\":[\"a\"]}}}")]
    public void Hcl_uses_json_inheritance_failures(string hcl, string json)
    {
        Assert.Equal(Assert.Throws<BakeException>(() => BakePlanParser.Parse(json)).Message,
            Assert.Throws<BakeException>(() => BakePlanParser.Parse(hcl)).Message);
    }
}
