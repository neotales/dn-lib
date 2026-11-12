using System.Text.Json;

using Neotales.Docker.Bake;

namespace Neotales.Docker.Bake.Tests
{

    [Trait(BakeTestTraits.Kind, BakeTestTraits.Unit)]
    public sealed class BakePlanParserTests
    {
        [Fact]
        public static void Parse_reads_one_target()
        {
            const string json = """
                {
                  "target": {
                    "app": {
                      "description": "web",
                      "context": ".",
                      "dockerfile": "Dockerfile",
                      "tags": ["app:latest"],
                      "args": { "FOO": "bar" },
                      "platforms": ["linux/amd64"],
                      "target": "release",
                      "no-cache": true,
                      "pull": false
                    }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var target = Assert.Single(plan.Targets);

            Assert.Empty(plan.Groups);
            Assert.Equal("app", target.Name);
            Assert.Equal(".", target.Context);
            Assert.Equal("Dockerfile", target.Dockerfile);
            Assert.Equal(["app:latest"], target.Tags);
            Assert.Equal("bar", target.Args["FOO"]);
            Assert.Equal(["linux/amd64"], target.Platforms);
            Assert.Equal("release", target.Stage);
            Assert.Equal(true, target.NoCache);
            Assert.Equal(false, target.Pull);
        }

        [Fact]
        public static void Parse_reads_a_group()
        {
            const string json = """
                {
                  "group": {
                    "default": {
                      "targets": ["web", "api"]
                    }
                  },
                  "target": {
                    "web": {
                      "context": "./web",
                      "dockerfile": "Dockerfile"
                    },
                    "api": {
                      "context": "./api",
                      "dockerfile": "Dockerfile"
                    }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var group = Assert.Single(plan.Groups);

            Assert.Equal("default", group.Name);
            Assert.Equal(["web", "api"], group.Targets);
            Assert.Equal(["web", "api"], plan.Targets.Select(target => target.Name));
            Assert.Equal("./web", plan.Targets[0].Context);
            Assert.Equal("./api", plan.Targets[1].Context);
        }

        [Fact]
        public static void Parse_copies_unset_fields_and_keeps_overrides()
        {
            const string json = """
                {
                  "target": {
                    "base": {
                      "context": ".",
                      "dockerfile": "Dockerfile",
                      "tags": ["app:base"],
                      "args": { "FOO": "base", "KEEP": "yes" },
                      "platforms": ["linux/amd64"],
                      "target": "build",
                      "no-cache": false,
                      "pull": true
                    },
                    "app": {
                      "inherits": ["base"],
                      "tags": ["app:latest"],
                      "args": { "FOO": "child" },
                      "target": "release",
                      "no-cache": true
                    }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var app = plan.Targets.Single(target => target.Name == "app");
            var baseTarget = plan.Targets.Single(target => target.Name == "base");

            Assert.Equal(".", app.Context);
            Assert.Equal("Dockerfile", app.Dockerfile);
            Assert.Equal(["app:latest"], app.Tags);
            Assert.Equal("child", app.Args["FOO"]);
            Assert.Equal("yes", app.Args["KEEP"]);
            Assert.Equal(["linux/amd64"], app.Platforms);
            Assert.Equal("release", app.Stage);
            Assert.Equal(true, app.NoCache);
            Assert.Equal(true, app.Pull);
            Assert.Equal(["app:base"], baseTarget.Tags);
            Assert.Equal("base", baseTarget.Args["FOO"]);
            Assert.Equal("build", baseTarget.Stage);
        }

        [Fact]
        public static void Parse_lets_a_later_inherit_override_an_earlier_one()
        {
            const string json = """
                {
                  "target": {
                    "first": { "context": "one", "dockerfile": "A" },
                    "second": { "context": "two" },
                    "app": { "inherits": ["first", "second"] }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var app = plan.Targets.Single(target => target.Name == "app");

            Assert.Equal("two", app.Context);
            Assert.Equal("A", app.Dockerfile);
        }

        [Fact]
        public static void Parse_rejects_invalid_json()
        {
            var error = Assert.Throws<BakeException>(
                () => BakePlanParser.Parse("{ \"target\": }"));

            Assert.Equal("Bake JSON is invalid.", error.Message);
            Assert.IsAssignableFrom<JsonException>(error.InnerException);
        }

        [Fact]
        public static void Parse_reads_hcl()
        {
            const string hcl = """
                group "default" {
                  targets = ["app"]
                }
                target "app" { context = "." }
                """;

            var plan = BakePlanParser.Parse(hcl);

            Assert.Equal("app", Assert.Single(plan.Targets).Name);
            Assert.Equal("app", Assert.Single(Assert.Single(plan.Groups).Targets));
        }

        [Fact]
        public static void Parse_rejects_a_missing_inherit()
        {
            const string json = """
                {
                  "target": {
                    "app": { "inherits": ["missing"] }
                  }
                }
                """;

            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(json));

            Assert.Contains("missing", error.Message, StringComparison.Ordinal);
            Assert.Contains("not defined", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public static void Parse_rejects_a_circular_inherit()
        {
            const string json = """
                {
                  "target": {
                    "a": { "inherits": ["b"] },
                    "b": { "inherits": ["a"] }
                  }
                }
                """;

            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(json));

            Assert.Contains("circular", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public static void Parse_rejects_a_group_target_that_is_not_defined()
        {
            const string json = """
                {
                  "group": {
                    "default": { "targets": ["missing"] }
                  }
                }
                """;

            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(json));

            Assert.Contains("missing", error.Message, StringComparison.Ordinal);
            Assert.Contains("not a target", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public static void Parse_removes_an_inherited_arg_that_the_child_nulls()
        {
            const string json = """
                {
                  "target": {
                    "base": { "args": { "KEEP": "yes", "DROP": "later" } },
                    "app": { "inherits": ["base"], "args": { "DROP": null } }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var app = plan.Targets.Single(target => target.Name == "app");

            Assert.Equal(["KEEP"], app.Args.Keys.OrderBy(key => key, StringComparer.Ordinal));
            Assert.Equal("yes", app.Args["KEEP"]);
        }

        [Fact]
        public static void Parse_resolves_inheritance_through_several_levels()
        {
            const string json = """
                {
                  "target": {
                    "a": { "context": "one", "dockerfile": "A", "args": { "KEEP": "yes" } },
                    "b": { "inherits": ["a"], "dockerfile": "B" },
                    "c": { "inherits": ["b"], "tags": ["c:latest"] }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var c = plan.Targets.Single(target => target.Name == "c");

            Assert.Equal("one", c.Context);
            Assert.Equal("B", c.Dockerfile);
            Assert.Equal(["c:latest"], c.Tags);
            Assert.Equal("yes", c.Args["KEEP"]);
        }

        [Fact]
        public static void Parse_treats_a_null_scalar_as_unset()
        {
            const string json = """
                {
                  "target": {
                    "base": { "context": "one", "dockerfile": "A", "no-cache": true, "tags": ["t"] },
                    "app": {
                      "inherits": ["base"],
                      "context": null,
                      "dockerfile": null,
                      "no-cache": null,
                      "tags": null
                    }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var app = plan.Targets.Single(target => target.Name == "app");

            // A null is how a child says "I do not set this", so the parent's value
            // survives rather than being replaced by nothing.
            Assert.Equal("one", app.Context);
            Assert.Equal("A", app.Dockerfile);
            Assert.Equal(true, app.NoCache);
            Assert.Equal(["t"], app.Tags);
        }

        [Fact]
        public static void Parse_ignores_a_target_field_it_does_not_model()
        {
            const string json = """
                {
                  "target": {
                    "app": {
                      "context": ".",
                      "description": "web",
                      "output": ["type=local,dest=out"],
                      "cache-from": ["type=registry"],
                      "ssh": ["default"], "secret": ["id=build-secret"],
                      "annotations": ["team=infra"],
                      "network": "front"
                    }
                  }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var app = Assert.Single(plan.Targets);

            // Every field above is one bake itself understands. None of them is carried
            // by BakeTarget, and none of them fails the parse either: the resolved
            // document is the subset, not a refusal.
            Assert.Equal(".", app.Context);
            Assert.Equal("app", app.Name);
        }

        [Fact]
        public static void Parse_rejects_a_non_boolean_no_cache()
        {
            const string json = """
                { "target": { "app": { "no-cache": "yes" } } }
                """;

            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(json));

            Assert.Contains("must be a boolean", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public static void Parse_rejects_a_non_string_context()
        {
            const string json = """
                { "target": { "app": { "context": 7 } } }
                """;

            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse(json));

            Assert.Contains("must be a string", error.Message, StringComparison.Ordinal);
        }

        [Fact]
        public static void Parse_rejects_a_root_that_is_not_an_object()
        {
            var error = Assert.Throws<BakeException>(() => BakePlanParser.Parse("[ \"app\" ]"));

            Assert.Equal("Bake JSON must be an object.", error.Message);
        }

        [Fact]
        public static void Parse_leaves_a_variable_reference_unsubstituted()
        {
            const string json = """
                {
                  "variable": { "TAG": "app:latest" },
                  "target": { "app": { "tags": ["${TAG}"] } }
                }
                """;

            var plan = BakePlanParser.Parse(json);
            var app = Assert.Single(plan.Targets);

            // The top level `variable` block is a bake feature this package does not
            // implement, so the reference reaches the plan as written. The
            // compatibility table records it as not supported, and this test is what
            // keeps the claim honest in both directions: a caller that sees a literal
            // ${TAG} learns from here that substituting it is their job.
            Assert.Equal(["${TAG}"], app.Tags);
        }
    }
}
