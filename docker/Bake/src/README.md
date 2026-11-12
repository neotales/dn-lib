# Neotales.Docker.Bake

Docker Bake JSON and subset HCL parsing, target resolution, and execution for .NET.

`BakePlanParser` resolves groups and inheritance without contacting a daemon.
`BakeExecutor` builds selected targets through the default Engine docker driver,
using `Neotales.Docker.BuildKit` and Engine `/grpc` and `/session`. It never shells
out or starts a daemon.

## Install

```bash
dotnet add package Neotales.Docker.Bake
```

## Use

Execute the file's `default` group or target:

```csharp
using Neotales.Docker;
using Neotales.Docker.Bake;

using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
using var engine = new DockerClientBuilder().Build();
var results = await new BakeExecutor(engine).ExecuteFileAsync(
    "docker-bake.json", cancellationToken: timeout.Token);
foreach (var result in results)
    Console.WriteLine($"{result.Key}: {result.Value.ExporterResponse.GetValueOrDefault("containerimage.digest")}");
```

Use `BakeExecutionOptions.Targets` for explicit targets/groups. Results are keyed
by target name; duplicate group entries build once. Without a `default` group or
target, supply a selection explicitly. Paths are relative to the Bake file's
directory, not the process working directory.

`BakeExecutor.CreateRequest(target, workingDirectory)` compiles a target without
reading files or secrets. The request exposes `SolveOptions`, deferred `Secrets`,
`SshMounts`, and `Outputs`; `BuildAsync` executes it. The parser alone remains
useful for inspecting plans:

```csharp
using Neotales.Docker.Bake;

var plan = BakePlanParser.Parse(await File.ReadAllTextAsync("docker-bake.json"));

foreach (var group in plan.Groups)
{
    Console.WriteLine($"{group.Name}: {string.Join(", ", group.Targets)}");
}

foreach (var target in plan.Targets)
{
    // Context, Dockerfile, tags, args, platforms, stage, no-cache and pull are
    // already resolved: `inherits` has been applied.
    Console.WriteLine($"{target.Name} -> {target.Context} {target.Dockerfile}");
}
```

`inherits` is resolved the way a bake file means it. A parent supplies the fields
the child does not set, a child replaces a key it does set, and a JSON null
*removes* a key rather than overriding it with an empty value:

```json
{
  "target": {
    "base": {
      "context": ".",
      "args": { "KEEP": "yes", "DROP": "later" }
    },
    "app": {
      "inherits": ["base"],
      "args": { "DROP": null }
    }
  }
}
```

`app.Args` is `{ "KEEP": "yes" }`. A later parent in the list wins over an earlier
one, and an unknown or circular inherit is an error rather than a partial result.

## HCL subset

HCL is parsed by `HclParser` and evaluated separately by `HclEvaluator` before
using the same inheritance and group resolution as JSON. Supported documents use
`variable "NAME" { default = <literal> }`, `${NAME}` or embedded variable
interpolation, `target`, and `group` blocks. Supported target attributes are:

- `context`, `dockerfile`, `target`, and `description`: strings.
- `tags`, `platforms`, and `inherits`: lists of strings.
- `args`, `labels`, and `contexts`: maps whose values are strings.
- `no-cache` and `pull`: booleans.
- `cache-from`, `cache-to`, `secret`, `ssh`, `attest`, and `output`: lists that may
  mix strings and maps whose values are strings, such as
  `["type=docker", { type = "oci", dest = "result.oci.tar" }]` for `output`.

Group `targets` is a list of strings. Interpolation applies inside string values,
including strings in lists and maps. Nested maps such as `attrs`, list-valued map
entries such as SSH `paths`, and other non-string map values are not accepted in
HCL. Unknown target or group attributes still fail closed and name the attribute.

Attributes and `${...}` accept `condition ? when_true : when_false`, including
nested conditionals and interpolated branch values. A condition is a boolean
literal, a boolean variable, or `==` / `!=` between strings, exact numeric tokens,
or booleans. Numeric equality compares source spelling, without rounding (so
`9007199254740993 != 9007199254740992` is true, as is `1.0 != 1.00`). For example:
`context = ENABLED ? "./release" : "./debug"` and
`tags = ["app:${TAG == "release" ? "stable" : "dev"}"]`.
Only the selected branch is evaluated; an unbound variable in the other branch
does not fail. Unsupported syntax in either branch still fails closed.

Boolean expressions also accept `left && right` and `left || right` in
attributes, `${...}`, conditionals, and for elements, keys, values, and conditions.
Operands must be booleans: literals, variables, equality comparisons, `and`, `or`,
or `not` calls, boolean-yielding conditionals, or other boolean operators.
Precedence from tightest to loosest is unary `!`, numeric comparisons, equality,
`&&`, `||`, then conditional;
parentheses can group expressions. Thus `a && b ? c : d` means
`(a && b) ? c : d`, and `a ? b : c && d` means `a ? b : (c && d)`.
Operators short-circuit: `&&` skips the right operand when the left is false;
`||` skips it when the left is true. An unbound variable on the skipped side
does not fail, but unsupported constructs on either side still fail by name.
An evaluated non-boolean operand fails and names the operator.

Numeric comparisons `left < right`, `left > right`, `left <= right`, and
`left >= right`, and boolean negation `!operand` work in attributes, `${...}`,
conditionals, for conditions, and template directives. Comparisons require numeric
tokens and compare their exact decimal values, not double approximations:
`9007199254740993 < 9007199254740994` is true, comparing the former to itself
with `<` is false, and even 400-digit integers compare exactly. Decimal scale
does not change ordering (`1.2300 <= 1.23` is true). A non-numeric operand or a
number without an exact token fails closed and names the operator; no rounding
or string-to-number coercion is used. Unary `!` accepts only booleans already
produced by the evaluator: `!true` is false and `!!true` is true; non-booleans
fail closed and name `!`. Thus `!a && b` means `(!a) && b`, and `a < b && c`
means `(a < b) && c`.

Attributes and values inside lists or maps also accept these for expressions:

```hcl
[for name in collection : element]
[for name in collection : element if condition]
{for name in collection : key => value}
{for name in collection : key => value if condition}
```

The collection must evaluate to a list or map (including a variable holding one).
The single binding receives each list element or map value, and is in scope only
in the result, key, value, and filter, not outside the expression. Results may use
the supported values, interpolation, conditionals, boolean operators, and pure functions; filters use
the same boolean/equality grammar and boolean-returning calls. Map result keys
must be strings and duplicates fail, naming the duplicate. A false filter skips
result evaluation; empty collections
and unselected conditional branches do not resolve unused names. Unsupported
syntax is rejected even in skipped results. For example:
`tags = [for tag in ["release", "skip"] : "app:${tag}" if tag != "skip"]`.

Attributes, `${...}`, conditional branches, and for elements, keys, values, and
filters accept nested calls to exactly these pure functions:

- `lower(string)`, `upper(string)`: invariant-case strings.
- `trimspace(string)`: removes leading and trailing whitespace.
- `replace(string, old, new)`: replaces every non-overlapping literal occurrence;
  an empty `old` is refused.
- `join(separator, list)`: joins a list of strings.
- `split(separator, string)`: returns a list of strings, retaining empty elements;
  an empty separator is refused.
- `length(string)` or `length(list)`: returns a number with an exact decimal-digits
  token (string length counts UTF-16 code units).
- `and(bool, bool)`, `or(bool, bool)`, `not(bool)`: return booleans.

Arguments evaluate left to right before the call; `and` and `or` do not
short-circuit. A selected unbound argument fails. Wrong arities and types name
the function. Any other function is refused by name, even in skipped branches or
for results. These calls perform no I/O and read no clock or environment.
Variable defaults remain literals, not function calls.

Overrides are caller-supplied strings, not process environment values:

```csharp
using Neotales.Docker.Bake;

var plan = BakePlanParser.Parse("""
    variable "TAG" { default = "dev" }
    target "app" { tags = ["app:${TAG}"] }
    """, new Dictionary<string, string> { ["TAG"] = "release" });
```

`HclEvaluator.Evaluate(document, variableOverrides)` accepts the same overrides.
Names are case-sensitive. An override replaces the declared default; omitted
names use their literal defaults. A declaration without a default requires an
override. An unknown override name fails closed and names that name. Values stay
strings (including empty strings), without template expansion or numeric coercion;
equality against a numeric default fails with a string/number type mismatch.
With nonempty overrides, all scalar equality comparisons require matching types;
empty overrides preserve the existing default-only comparison behavior.
The no-override overloads use defaults only, even if an environment variable has
the same name. Neither evaluator nor parser reads the environment, files, or clock.

Strings that support interpolation also support these template directives:

```hcl
"%{if condition}taken%{endif}"
"%{if condition}taken%{else}other%{endif}"
"%{for name in collection}element: ${name}%{endfor}"
```

Conditions and collections use the expression grammar above, including boolean
operators, equality, calls, and caller overrides. Conditions must be booleans;
collections must be lists or maps (map iteration uses values in source order).
Directives can nest. A for binding exists only inside its body and can shadow an
outer name. Only the selected if branch resolves values; empty loops resolve no
body references. Unsupported syntax is still refused in every branch and body.
Unclosed directives fail closed and name the directive.

A tilde immediately after `%{` strips preceding literal whitespace; a tilde
immediately before `}` strips following literal whitespace, including newlines
represented by quoted-string escapes. For example,
`"before %{~if true~} taken %{~endif~} after"` produces `beforetakenafter`.
Variable defaults remain literal; labels and map keys do not expand templates.

String values in attributes, lists, and maps also accept both heredoc forms:

```hcl
description = <<TEXT
Build ${TAG}
TEXT
args = { MESSAGE = <<-TEXT
  %{if TAG == "release"}Release ${TAG}%{else}Development%{endif}
  TEXT
}
```

The marker is an identifier. For `<<`, the closing line contains only that
identifier; `<<-` also permits leading spaces or tabs and strips that closing
indentation (up to that many leading spaces or tabs) from every body line.
The closing marker and the newline immediately before it are not part of the
value. Body text is literal (backslashes are not escapes), but `${...}`,
`%{if}`, `%{for}`, caller overrides, and tilde whitespace trim work as in quoted
strings. Refused body constructs still fail closed by name, even in skipped
branches; an unclosed heredoc fails closed and names the heredoc.

Attributes, `${...}`, conditionals, for expressions, and templates also accept
these splat forms:

```hcl
tags = ["app:one", "app:two"][*]
names = [{ name = "first" }, { name = "second" }][*].name
single = { name = "first" }.*.name
```

`subject[*]` requires a list or null: a list is returned unchanged and null
becomes an empty list; any other subject fails closed and names the splat.
`subject[*].key` and `subject.*.key` project the identifier `key` from each map
element, with `subject.*` wrapping a non-list subject as a one-element list.
`null.*.key` is an empty list. A projected attribute must be a string, number,
boolean, or null; a missing key, a non-map element, or a list or map attribute
fails closed and names the splat. Projected numeric tokens keep their exact
source spelling. A bare `subject.*` with no attribute is refused while parsing.

Selected unbound variables and variables with neither override nor default fail.
Unknown directives are refused by construct name; a bare `.*` is refused while
parsing. Overrides must be supplied through the overload, not top-level HCL
attributes. JSON declares no HCL variables, so nonempty overrides fail closed;
otherwise JSON behavior is unchanged, including its literal handling of
`${NAME}` strings.

### Modules

A module block expands only through
`BakePlanParser.Parse(text, variableOverrides, moduleSources)`, which is the only
overload that takes the map. `BakePlanParser.Parse(string)` keeps refusing a
module block and naming `module`, and nothing on that path looks for a source.

`source` is a key into the caller-supplied map of HCL text, never a path, a URL,
or an environment variable:

```csharp
var plan = BakePlanParser.Parse("""
    module "edge" {
      source = "child"
      TAG = "release"
    }
    """, new Dictionary<string, string>(),
    new Dictionary<string, string>
    {
        ["child"] = """
            variable "TAG" { default = "dev" }
            target "web" { tags = ["app:${TAG}"] }
            """,
    });

// plan.Targets[0].Name is "edge.web" and its tag is "app:release".
```

Attributes other than `source` are string overrides for variables the child
declares, with the same rules as caller overrides above. A non-string override
fails closed and names the attribute, and an override for a variable the child
does not declare fails closed and names it. Nested modules expand against the
same map before the child is evaluated, and every label is prefixed with its
module name and a dot, so a target `web` inside module `inner` inside module
`edge` is `edge.inner.web`. A label that already exists after prefixing fails
closed and names the duplicate. A cycle fails closed and names the cycle, and
the expanded document contains no module blocks.

Expansion lives in `Neotales.Hcl.Modules` (`HclModuleExpander`); `Neotales.Hcl`
does not reference it. The expander reads no file, environment variable, or
network resource.

This is not a Compose document or Dockerfile parser. It reads the Bake file's
own grammar and sends Dockerfiles to BuildKit.

### Execution fields and boundaries

Execution carries args, tags, platforms, stage, pull/no-cache, labels, contexts,
`cache-from`, `cache-to`, `secret`, `ssh`, `attest`, and `output`. JSON flag arrays
accept CSV strings or JSON objects (including `attrs` objects); HCL flag lists use
the restricted string-map shapes above. Inheritance merges
secrets by ID, SSH mounts by ID, attestations by type, cache imports, and map keys;
child cache exports and outputs replace inherited lists. Parsing preserves extra
JSON fields in `BakeTarget.Options`; execution refuses unimplemented fields rather
than silently building a different target.

- Cache sources/exports use daemon-side backends, such as registry and inline.
  Local cache directories require a content-store provider and are refused.
- Secrets use file or env sources. `BakeExecutionOptions.Environment` supplies
  explicit env values; the process environment is not read for secrets. In-memory
  `Secrets` override matching sources. Values are limited to 500 KiB.
- SSH forwards existing agent sockets, including the default agent; private-key
  files and multiple paths per mount are not supported by the BuildKit provider.
- Default/docker outputs load into the Engine; image/registry outputs use its
  image exporter. Docker/OCI/tar file outputs are captured and written to `dest`.
  Local outputs are materialized from a tar export, refusing links and special
  files. `cacheonly` does not accidentally load an image. Stdout and directory-form
  OCI/docker outputs are refused.
- File access defaults to the Bake file's directory. Explicit `ReadRoots` and
  `WriteRoots` can widen it. Symlinks and output archive traversal are refused;
  existing output files are replaced. Cancellation/failure does not roll back
  images or completed outputs, and host outputs may be partial.
- Contexts can be local directories or daemon-resolved sources. Main contexts
  must be local. Linked target and OCI-layout contexts are refused.
- Exporter/attestation support still depends on the Engine's image store, as it
  does with Buildx. Registry cache and attestations need the containerd image store.

The old `ComposeBuildSupport.ExplainGap` describes only the legacy Engine
`POST /build` boundary, not `BakeExecutor`.

## Compatibility

The [compatibility table](../../docs/compatibility.md) is measured against a dated
bake specification baseline, and every `Supported` row names the test that proves
it.

## Licence

MIT. See [LICENSE.md](../../../../LICENSE.md).
