# Neotales.GoTemplate

A Go `text/template` rendering engine with no host access. It parses the Go
template grammar and renders it against typed data and a function registry the
caller supplies, so the same template against the same data gives the same text
on every machine.

## What it does

- **`Template.Parse` and `Template.Render`** are the whole entry point. Parse
  produces an immutable template; render takes a `TemplateValue` and a
  `TemplateRenderOptions` and returns a string. Nothing else is required to
  render a template.
- **The grammar.** Interpolation `{{ .field }}`, pipelines `{{ .x | upper }}`,
  `if` with `else`, `with`, `range` over a list or a map, variable declaration
  and reference, `define` and `template`, trim markers `{{-` and `-}}` and
  comments `{{/* */}}`. An action this package does not implement is refused at
  parse time with a diagnostic naming the line, not silently ignored at render
  time.
- **`TemplateValue` is the data model**, and it is explicit: null, string,
  boolean, number, list, map, and object. A number keeps the text it was written
  as, because Go templates treat a number as text and a round trip through a
  `double` changes the digits. `FromJsonElement` adapts a parsed
  `JsonDocument`; JSON numbers come through as their original text and JSON null
  as `TemplateValue.Null`. Everything except a map is immutable.
- **`TemplateFunctionRegistry` is the only way a template reaches anything.**
  It is immutable, names must be ASCII identifiers, the `__neotales_` prefix is
  reserved for the renderer, and a function is a
  `Func<TemplateFunctionInvocation, TemplateValue>`. A function inspects its
  arguments with `TryGetString`, `TryGetBoolean`, `TryGetList` and `TryGetMap`,
  so it never touches an implementation type, and it renders a compound argument
  with `invocation.RenderArgument` so the rendering is bounded by the same limits
  as the template's.
- **Both phases are bounded.** `TemplateParseOptions` holds the source length
  and the syntax nesting. `TemplateRenderOptions` holds the output length, the
  range iterations, the function calls, the total evaluations, the rendering
  depth and a cancellation token. A limit of zero or less is unlimited, and the
  default total work limit is a million evaluations. A named template expansion
  is charged for even when it renders nothing, which is what stops an acyclic
  fan-out of templates from being free.
- **Diagnostics are data.** `TemplateDiagnostic` carries a
  `TemplateDiagnosticCode`, a message and a `TemplateSourceSpan` when the
  failure has a position, and a parse error names the template the caller named
  through `TemplateParseOptions.Name`. The codes are stable, so a caller can
  branch on them.

## What it does not do

- It does not escape its output. `Render` returns plain text. Putting that text
  in a page, an attribute or a script is the caller's problem, and
  [Neotales.GoTemplate.Html](../GoTemplate.Html/README.md) is the package that
  escapes for a markup context.
- It does not reach the host. No environment variable, file, network, clock,
  random source or process state is in scope, and a template can only call a
  function the caller registered. That is the whole safety argument, and it is
  why a template cannot be a remote code execution surface.
- It does not implement all of Go's `text/template`. Methods, reflection,
  execution-time variable reassignment, `break` and `continue` are refused, and
  the [compatibility table](../../docs/compatibility.md) says which is which.
- A map value is mutable, because Go has a `set` action. Do not share one map
  value between two renders that can mutate it. Everything else is immutable and
  safe to share.
- A missing value fails by default. `TemplateMissingValueBehavior.Null` opts
  into the Go and Sprig behaviour of rendering it as empty, which is how a
  template that reads an optional field has to be written.

## Usage

```csharp
using Neotales.GoTemplate;

Template template = Template.Parse("hello {{ .name }}");
TemplateValue data = TemplateValue.Map([new("name", TemplateValue.String("world"))]);

Console.WriteLine(template.Render(data));
// hello world
```

```csharp
// A function is the only way a template reaches anything.
TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty
    .With("shout", invocation => invocation.GetString(0).ToUpperInvariant());

string text = Template.Parse("{{ .name | shout }}")
    .Render(data, new TemplateRenderOptions { Functions = functions });
```

```csharp
// JSON in, through the explicit data model rather than by reflection.
using JsonDocument document = JsonDocument.Parse("""{"name":"world"}""");
TemplateValue value = TemplateValue.FromJsonElement(document.RootElement);
```

```csharp
// Bound the work. Every limit is a count, and a limit of zero or less is
// unlimited rather than "nothing is allowed".
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
string text = template.Render(value, new TemplateRenderOptions
{
    CancellationToken = cancellation.Token,
    MaximumOutputLength = 64 * 1024,
    MaximumIterations = 10_000,
});
```

## Compatibility

Windows, Linux and macOS, no native code, no third party dependency. Marked
trimmable with the trim analyzer on, because a template engine that a trimmed
application cannot use is not much of an engine.

The supported and refused Go surface, with the test that proves each row, is in
the [compatibility table](../../docs/compatibility.md).

Part of the `template` group, released with
[Neotales.GoTemplate.Html](../GoTemplate.Html/README.md) under the
`template-v` tag.
