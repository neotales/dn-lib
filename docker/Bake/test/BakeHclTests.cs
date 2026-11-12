using System.Text.Json;

namespace Neotales.Docker.Bake.Tests;

// Public parser contract: plans must agree across the two document formats.
public sealed class BakeHclTests
{
    [Fact]
    public void Caller_overrides_replace_defaults_and_omitted_names_keep_defaults()
    {
        var plan = BakePlanParser.Parse("""
            variable "TAG" { default = "default" }
            variable "CONTEXT" { default = "fallback" }
            variable "REQUIRED" {}
            target "app" { tags = ["app:${TAG}"] context = CONTEXT args = { VALUE = REQUIRED } }
            """, new Dictionary<string, string> { ["TAG"] = "release", ["REQUIRED"] = "42" });
        var target = Assert.Single(plan.Targets);
        Assert.Equal(["app:release"], target.Tags);
        Assert.Equal("fallback", target.Context);
        Assert.Equal("42", target.Args["VALUE"]);
    }

    [Theory]
    [InlineData("variable \"TAG\" { default = \"default\" } target \"app\" {}")]
    [InlineData("{\"target\":{\"app\":{}}}")]
    public void Unknown_override_names_fail_closed(string input)
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(
            input, new Dictionary<string, string> { ["UNKNOWN_OVERRIDE"] = "value" }));
        Assert.Contains("undeclared variable 'UNKNOWN_OVERRIDE'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Numeric_comparison_does_not_coerce_or_round_an_override()
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse("""
            variable "NUMBER" { default = 9007199254740993 }
            variable "EXPECTED" { default = 9007199254740993 }
            target "app" { context = NUMBER == EXPECTED ? "yes" : "no" }
            """, new Dictionary<string, string> { ["NUMBER"] = "9007199254740993" }));
        Assert.Contains("type mismatch", error.Message, StringComparison.Ordinal);
        Assert.Contains("string", error.Message, StringComparison.Ordinal);
        Assert.Contains("number", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void No_override_calls_ignore_the_process_environment()
    {
        const string name = "NEOTALES_HCL_OVERRIDE_TEST_VALUE";
        const string input = """
            variable "NEOTALES_HCL_OVERRIDE_TEST_VALUE" { default = "default" }
            target "app" { context = NEOTALES_HCL_OVERRIDE_TEST_VALUE }
            """;
        Environment.SetEnvironmentVariable(name, "environment");
        try
        {
            Assert.Equal("default", Assert.Single(BakePlanParser.Parse(input).Targets).Context);
            var evaluated = Neotales.Hcl.HclEvaluator.Evaluate(Neotales.Hcl.HclParser.Parse(input));
            Assert.Equal("default", Assert.Single(Assert.Single(evaluated.Blocks).Attributes).Value.Text);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void Boolean_operators_build_a_plan_with_lazy_operands_and_conditional_precedence()
    {
        var plan = BakePlanParser.Parse("""
            variable "ENABLED" { default = true }
            target "app" {
              pull = ENABLED || UNKNOWN
              no-cache = false && UNKNOWN
              context = true && false ? "wrong" : "app"
              description = "${true ? true : false && false}"
              tags = [for tag in ["one", "skip"] : tag == "one" && ENABLED ? "app:${tag}" : UNKNOWN if tag != "skip" || false]
              args = {for name in ["VERSION"] : ENABLED && true ? name : UNKNOWN => false || ENABLED ? "1" : UNKNOWN if ENABLED && true}
            }
            """);
        var target = Assert.Single(plan.Targets);
        Assert.True(target.Pull);
        Assert.False(target.NoCache);
        Assert.Equal("app", target.Context);
        Assert.Equal("true", target.Options["description"].GetString());
        Assert.Equal(["app:one"], target.Tags);
        Assert.Equal("1", target.Args["VERSION"]);
    }

    [Fact]
    public void Pure_calls_build_a_plan_without_external_inputs()
    {
        var plan = BakePlanParser.Parse("""
            target "app" {
              context = trimspace(lower(" APP "))
              tags = [for tag in split(",", "ONE,TWO") : "app:${lower(tag)}" if not(tag == "TWO")]
              args = {for name in ["version"] : upper(name) => replace(join("-", [name, "one"]), "one", "1")}
              description = "${length(split(",", "a,b"))}"
              pull = and(true, or(false, true))
              target = true ? upper("release") : lower(UNKNOWN)
            }
            """);
        var target = Assert.Single(plan.Targets);
        Assert.Equal("app", target.Context);
        Assert.Equal(["app:one"], target.Tags);
        Assert.Equal("version-1", target.Args["VERSION"]);
        Assert.Equal("2", target.Options["description"].GetString());
        Assert.True(target.Pull);
        Assert.Equal("RELEASE", target.Stage);
    }

    [Fact]
    public void List_for_builds_interpolated_tags_and_filters_before_evaluating_results()
    {
        var plan = BakePlanParser.Parse("""
            variable "TAGS" { default = ["release", "skip"] }
            target "app" {
              tags = [for tag in TAGS : tag == "release" ? "app:${tag}" : UNKNOWN if tag != "skip"]
            }
            """);
        Assert.Equal(["app:release"], Assert.Single(plan.Targets).Tags);
    }

    [Fact]
    public void Map_for_builds_args_from_map_values()
    {
        var plan = BakePlanParser.Parse("""
            target "app" {
              args = {for name in { a = "VERSION", b = "SKIP" } : "${name}" => true ? "value-${name}" : UNKNOWN if name != "SKIP"}
              tags = [for tag in ["one", "two"] : "app:${tag}"]
            }
            """);
        var target = Assert.Single(plan.Targets);
        Assert.Equal("value-VERSION", Assert.Single(target.Args).Value);
        Assert.True(target.Args.ContainsKey("VERSION"));
        Assert.Equal(["app:one", "app:two"], target.Tags);
    }

    [Theory]
    [InlineData("tags = [for name in [\"one\"] : name] context = name", "unbound variable 'name'")]
    [InlineData("tags = [for name in [] : name.*]", "splat")]
    [InlineData("tags = [for name in [] : unsupported_function(name)]", "unsupported_function")]
    [InlineData("tags = [for name in [\"one\"] : name if true && 1]", "&&")]
    [InlineData("tags = [for name in [\"one\"] : name if false || 1]", "||")]
    [InlineData("args = {for name in [\"one\", \"two\"] : \"same\" => name}", "duplicate map key 'same'")]
    public void For_expression_failures_name_the_construct(string attributes, string construct)
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse($$"""
            target "app" { {{attributes}} }
            """));
        Assert.Contains(construct, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("}")]
    [InlineData("{")]
    public void Nested_conditional_interpolation_preserves_a_quoted_brace(string brace)
    {
        var plan = BakePlanParser.Parse($$"""
            target "app" { context = "${true ? "${true ? "{{brace}}" : "x"}" : "no"}" }
            """);
        Assert.Equal(brace, Assert.Single(plan.Targets).Context);
    }

    [Theory]
    [InlineData("\"${true ? \"yes\" : [\"a\"].*}\"")]
    [InlineData("true ? \"yes\" : [\"a\"].*")]
    [InlineData("true ? \"yes\" : { a = \"a\" }.*")]
    public void Refuses_a_bare_attribute_splat_in_an_unselected_branch_by_name(string expression)
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse($$"""
            target "app" { context = {{expression}} }
            """));
        Assert.Contains("splat", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("true ? \"yes\" : \"no\"", "yes")]
    [InlineData("1 < 2 ? \"yes\" : \"no\"", "yes")]
    [InlineData("\"${1 > 2 ? \"yes\" : \"no\"}\"", "no")]
    [InlineData("false ? \"yes\" : \"no\"", "no")]
    [InlineData("ENABLED ? \"yes\" : \"no\"", "yes")]
    [InlineData("9007199254740993 == 9007199254740993 ? \"yes\" : \"no\"", "yes")]
    [InlineData("9007199254740993 == 9007199254740992 ? \"yes\" : \"no\"", "no")]
    [InlineData("9007199254740993 != 9007199254740992 ? \"yes\" : \"no\"", "yes")]
    [InlineData("1.0 == 1.00 ? \"yes\" : \"no\"", "no")]
    [InlineData("\"${TAG == \"release\" ? \"yes\" : \"no\"}\"", "yes")]
    [InlineData("true ? \"${TAG}\" : UNKNOWN", "release")]
    [InlineData("false ? UNKNOWN : \"${TAG}\"", "release")]
    [InlineData("true ? false ? \"wrong\" : \"yes\" : \"no\"", "yes")]
    [InlineData("false ? \"no\" : true ? \"yes\" : \"wrong\"", "yes")]
    [InlineData("\"${true ? \"${TAG}\" : UNKNOWN}\"", "release")]
    [InlineData("\"${false ? UNKNOWN : \"yes\"}\"", "yes")]
    [InlineData("true ? \"yes\" : \"${UNKNOWN}\"", "yes")]
    [InlineData("\"${9007199254740993 == 9007199254740993 ? \"yes\" : \"no\"}\"", "yes")]
    [InlineData("\"${9007199254740993 != 9007199254740992 ? \"yes\" : \"no\"}\"", "yes")]
    [InlineData("\"${true ? \"}\" : \"no\"}\"", "}")]
    [InlineData("true == ENABLED ? \"yes\" : \"no\"", "yes")]
    [InlineData("TAG != \"debug\" ? \"yes\" : \"no\"", "yes")]
    public void Conditional_evaluates_only_the_selected_branch(string expression, string expected)
    {
        var plan = BakePlanParser.Parse($$"""
            variable "ENABLED" { default = true }
            variable "TAG" { default = "release" }
            target "app" { context = {{expression}} }
            """);
        Assert.Equal(expected, Assert.Single(plan.Targets).Context);
    }

    [Theory]
    [InlineData("1 < 2")]
    [InlineData("2 > 1")]
    [InlineData("2 <= 2")]
    [InlineData("2 >= 2")]
    [InlineData("!false")]
    public void Comparison_and_negation_work_through_Bake(string expression)
    {
        var plan = BakePlanParser.Parse($$"""
            target "app" {
              pull = {{expression}}
              context = "${{{expression}}}"
              dockerfile = {{expression}} ? "Dockerfile" : UNKNOWN
              tags = [for name in ["app:yes"] : name if {{expression}}]
              args = { RESULT = "%{if {{expression}}}yes%{else}no%{endif}" }
            }
            """);
        var target = Assert.Single(plan.Targets);
        Assert.True(target.Pull);
        Assert.Equal("true", target.Context);
        Assert.Equal("Dockerfile", target.Dockerfile);
        Assert.Equal("app:yes", Assert.Single(target.Tags));
        Assert.Equal("yes", target.Args["RESULT"]);
    }

    [Fact]
    public void Conditional_selects_collection_values()
    {
        var actual = BakePlanParser.Parse("""
            target "app" {
              tags = true ? ["app:yes"] : UNKNOWN
              args = false ? UNKNOWN : { SELECTED = "yes" }
              pull = false ? UNKNOWN : true
            }
            """);
        var expected = BakePlanParser.Parse("""
            {"target":{"app":{"tags":["app:yes"],"args":{"SELECTED":"yes"},"pull":true}}}
            """);
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
    }

    [Theory]
    [InlineData("9007199254740993")]
    [InlineData("-9007199254740993")]
    [InlineData("1.2300")]
    [InlineData("-0")]
    public void Numeric_defaults_keep_the_exact_source_token(string number)
    {
        AssertNumericDefaultIsExact(number);
    }

    [Fact]
    public void Numeric_default_that_overflows_double_keeps_all_400_digits()
    {
        AssertNumericDefaultIsExact(new string('9', 400));
    }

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

    [Fact]
    public void Hcl_matches_json_requests_with_advanced_fields_and_inheritance()
    {
        var actual = BakePlanParser.Parse("""
            variable "TAG" { default = "test" }
            variable "VERSION" { default = 9007199254740993 }
            target "base" {
              context = "."
              tags = ["app:${TAG}"]
              args = { VERSION = "${VERSION}" }
              description = "Build ${TAG}"
              labels = { version = "${VERSION}" }
              contexts = { assets = "./${TAG}" }
              cache-from = ["example/cache:${TAG}", { type = "registry", ref = "example/other:${TAG}" }]
              cache-to = ["type=inline", { type = "registry", ref = "example/cache:${TAG}", mode = "max" }]
              secret = ["id=token,type=env,src=BUILD_TOKEN", { id = "file", src = "not-read-${TAG}.txt" }]
              ssh = ["git=agent-${TAG}.sock", { id = "default" }]
              attest = ["type=provenance,mode=max", { type = "sbom", generator = "example/sbom:${TAG}" }]
              output = ["type=docker", { type = "oci", dest = "result-${TAG}.oci.tar", compression = "gzip" }]
            }
            target "app" {
              inherits = ["base"]
              description = "Inherited ${TAG}"
              labels = { extra = "${TAG}" }
              contexts = { extra = "./extra-${TAG}" }
              secret = [{ id = "token", type = "env", env = "OTHER_TOKEN" }]
              attest = [{ type = "provenance", mode = "min" }]
              output = ["type=docker"]
            }
            group "default" { targets = ["app"] }
            """);
        var expected = BakePlanParser.Parse("""
            {"target":{
              "base":{
                "context":".","tags":["app:test"],"args":{"VERSION":"9007199254740993"},
                "description":"Build test","labels":{"version":"9007199254740993"},
                "contexts":{"assets":"./test"},
                "cache-from":["example/cache:test",{"type":"registry","ref":"example/other:test"}],
                "cache-to":["type=inline",{"type":"registry","ref":"example/cache:test","mode":"max"}],
                "secret":["id=token,type=env,src=BUILD_TOKEN",{"id":"file","src":"not-read-test.txt"}],
                "ssh":["git=agent-test.sock",{"id":"default"}],
                "attest":["type=provenance,mode=max",{"type":"sbom","generator":"example/sbom:test"}],
                "output":["type=docker",{"type":"oci","dest":"result-test.oci.tar","compression":"gzip"}]
              },
              "app":{
                "inherits":["base"],"description":"Inherited test","labels":{"extra":"test"},
                "contexts":{"extra":"./extra-test"},"secret":[{"id":"token","type":"env","env":"OTHER_TOKEN"}],
                "attest":[{"type":"provenance","mode":"min"}],"output":["type=docker"]
              }
            },"group":{"default":{"targets":["app"]}}}
            """);
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
        foreach (var target in actual.Targets)
        {
            var expectedTarget = expected.Targets.Single(candidate => candidate.Name == target.Name);
            Assert.Equal(
                JsonSerializer.Serialize(BakeExecutor.CreateRequest(expectedTarget, AppContext.BaseDirectory)),
                JsonSerializer.Serialize(BakeExecutor.CreateRequest(target, AppContext.BaseDirectory)));
        }
    }

    [Fact]
    public void Quoted_template_directives_render_bake_fields_with_overrides()
    {
        var plan = BakePlanParser.Parse("""
            variable "MODE" { default = "off" }
            target "app" {
              context = " %{~if MODE == "on" && true~} . %{~else~}${UNKNOWN}%{~endif~} "
              tags = ["%{for name in split(",", MODE)}app:${name}%{endfor}"]
            }
            """, new Dictionary<string, string> { ["MODE"] = "on" });
        var target = Assert.Single(plan.Targets);
        Assert.Equal(".", target.Context);
        Assert.Equal("app:on", Assert.Single(target.Tags));
    }

    [Fact]
    public void Heredocs_render_attributes_lists_and_maps_with_variable_overrides()
    {
        var plan = BakePlanParser.Parse("""
            variable "TAG" { default = "dev" }
            target "app" {
              description = <<TEXT
            first
            second
            TEXT
              tags = [<<-TAG_TEXT
                app:${TAG}
                TAG_TEXT
              ]
              args = { VALUE = <<-ARG_TEXT
                %{if TAG == "release"}%{for name in [TAG]}${upper(name)}%{endfor}%{else}${UNKNOWN}%{endif}
                ARG_TEXT
              }
            }
            """, new Dictionary<string, string> { ["TAG"] = "release" });
        var target = Assert.Single(plan.Targets);
        Assert.Equal("first\nsecond", target.Options["description"].GetString());
        Assert.Equal("app:release", Assert.Single(target.Tags));
        Assert.Equal("RELEASE", target.Args["VALUE"]);
    }

    [Theory]
    [InlineData("target \"app\" { tags = [\"${UNKNOWN}\"] }", "unbound variable")]
    [InlineData("variable \"TAG\" {}", "default")]
    [InlineData("target \"app\" { tags = [for x in xs : x] }", "unbound variable")]
    [InlineData("target \"app\" { tags = 1[*] }", "splat")]
    [InlineData("target \"app\" { context = unsupported_function(\"x\") }", "unsupported_function")]
    [InlineData("target \"app\" { context = true ? UNKNOWN : \"b\" }", "unbound variable")]
    [InlineData("target \"app\" { context = false ? \"a\" : UNKNOWN }", "unbound variable")]
    [InlineData("target \"app\" { context = \"${false ? \"a\" : UNKNOWN}\" }", "unbound variable")]
    [InlineData("target \"app\" { context = 1 ? \"a\" : \"b\" }", "boolean")]
    [InlineData("target \"app\" { context = true ? \"a\" : unsupported_function(\"b\") }", "unsupported_function")]
    [InlineData("target \"app\" { context = true ? \"a\" : xs.* }", "splat")]
    [InlineData("target \"app\" { context = true ? \"a\" : \"%{ unsupported }b\" }", "directive")]
    [InlineData("target \"app\" { context = true ? \"a\" : \"${unsupported_function(\"b\")}\" }", "unsupported_function")]
    [InlineData("target \"app\" { context = false ? \"${UNKNOWN}\" : unsupported_function(\"b\") }", "unsupported_function")]
    [InlineData("target \"app\" { context = true ? \"a\" : <<EOF\n${xs.*}\nEOF\n }", "splat")]
    [InlineData("target \"app\" { context = \"${false ? \"%{ unsupported }b\" : \"a\"}\" }", "directive")]
    [InlineData("target \"app\" { context = \"${true ? \"a\" : xs.*}\" }", "splat")]
    [InlineData("target \"app\" { context = \"${true ? \"a\" : true && value.*}\" }", "splat")]
    [InlineData("target \"app\" { context = \"${true ? \"a\" : unsupported_function(\"b\")}\" }", "unsupported_function")]
    [InlineData("target \"app\" { context = true && 1 ? \"a\" : \"b\" }", "&&")]
    [InlineData("target \"app\" { context = false || 1 ? \"a\" : \"b\" }", "||")]
    [InlineData("target \"app\" { context = \"%{ if true }x\" }", "if")]
    [InlineData("target \"app\" { context = <<EOF\nx\n }", "heredoc")]
    [InlineData("module \"app\" {}", "module")]
    [InlineData("variable \"TAG\" { default = \"x\" override = \"y\" }", "override")]
    [InlineData("target \"app\" { unknown-option = [\"type=docker\"] }", "unknown-option")]
    [InlineData("target \"app\" { labels = { version = 1 } }", "labels")]
    [InlineData("target \"app\" { contexts = { assets = true } }", "contexts")]
    [InlineData("target \"app\" { description = false }", "description")]
    [InlineData("target \"app\" { output = [{ type = 1 }] }", "output")]
    [InlineData("target \"app\" { cache-from = [false] }", "cache-from")]
    [InlineData("target \"app\" { cache-to = [{ type = true }] }", "cache-to")]
    [InlineData("target \"app\" { secret = [{ id = null }] }", "secret")]
    [InlineData("target \"app\" { ssh = [{ paths = [\"agent.sock\"] }] }", "ssh")]
    [InlineData("target \"app\" { attest = [{ attrs = { mode = \"max\" } }] }", "attest")]
    [InlineData("target \"app\" { output = [{ type = \"docker\", type = \"oci\" }] }", "duplicate")]
    [InlineData("target \"app\" { context = \"${upper(TAG)}\" }", "unbound variable")]
    [InlineData("target \"app\" { context = \"${true ? TAG : OTHER}\" }", "unbound variable")]
    [InlineData("target \"app\" { context = \"${1[*]}\" }", "splat")]
    [InlineData("target \"app\" { context = \"\\q\" }", "string escape")]
    [InlineData("target \"app\" { context = \"${unsupported_function(\"x\")}\" }", "unsupported_function")]
    [InlineData("target \"app\" { args = {for x in xs : x => x} }", "unbound variable")]
    [InlineData("target \"app\" { tags = [true] }", "tags")]
    [InlineData("target \"app\" { args = { VERSION = 1 } }", "args")]
    [InlineData("target \"app\" { context = \".\" nested {} }", "nested block")]
    [InlineData("target \"app\" { context = \".\" context = \"other\" }", "duplicate")]
    [InlineData("target \"app\" {} target \"app\" {}", "duplicate")]
    [InlineData("target \"app\" { args = { A = \"one\", A = \"two\" } }", "duplicate")]
    [InlineData("variable \"TAG\" { default = \"${upper(\"x\")}\" }", "default template")]
    [InlineData("target \"app\" { context = \"%{ for x in [\"a\"] }${x}\" }", "for")]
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

    [Fact]
    public void A_module_block_expands_only_through_the_source_overload()
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(
            """module "edge" { source = "child" }"""));
        Assert.Contains("module", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_source_overload_expands_a_module_and_prefixes_its_target()
    {
        var plan = BakePlanParser.Parse(
            """
            module "edge" {
              source = "child"
              TAG = "release"
            }
            """,
            new Dictionary<string, string>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    variable "TAG" { default = "dev" }
                    target "web" { context = "." tags = ["app:${TAG}"] }
                    """,
            });
        var target = Assert.Single(plan.Targets);
        Assert.Equal("edge.web", target.Name);
        Assert.Equal(".", target.Context);
        Assert.Equal(["app:release"], target.Tags);
    }

    [Fact]
    public void The_source_overload_points_a_module_group_at_the_module_target()
    {
        var plan = BakePlanParser.Parse(
            """
            module "edge" { source = "child" }
            target "web" { context = "outer" }
            """,
            new Dictionary<string, string>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["child"] = """
                    target "web" { context = "inner" }
                    group "default" { targets = ["web"] }
                    """,
            });
        var group = Assert.Single(plan.Groups);
        Assert.Equal("edge.default", group.Name);
        Assert.Equal(["edge.web"], group.Targets);
        Assert.Equal("inner", Assert.Single(plan.Targets, target => target.Name == "edge.web").Context);
        Assert.Equal("outer", Assert.Single(plan.Targets, target => target.Name == "web").Context);
    }

    [Fact]
    public void The_source_overload_fails_closed_on_a_cycle_and_names_it()
    {
        var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(
            """module "outer" { source = "a" }""",
            new Dictionary<string, string>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["a"] = """module "next" { source = "b" }""",
                ["b"] = """module "next" { source = "a" }""",
            }));
        Assert.Contains("cycle", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'a'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'b'", error.Message, StringComparison.Ordinal);
    }

    private static void AssertNumericDefaultIsExact(string number)
    {
        var plan = BakePlanParser.Parse($$"""
            variable "VERSION" { default = {{number}} }
            target "app" { args = { VERSION = "${VERSION}", EMBEDDED = "prefix${VERSION}suffix" } }
            """);
        var target = Assert.Single(plan.Targets);
        Assert.Equal(number, target.Args["VERSION"]);
        Assert.Equal("prefix" + number + "suffix", target.Args["EMBEDDED"]);
    }
}
