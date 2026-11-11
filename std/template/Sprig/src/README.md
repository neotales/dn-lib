# Neotales.Sprig

Sprig-compatible template helpers for
[Neotales.GoTemplate](../GoTemplate/README.md), registered as one immutable
function registry. A template written against Sprig renders the same way here,
including the Go spellings for durations, dates, paths, URLs, semantic versions
and template values.

## What it does

- **`SprigFunctions.CreateRegistry()` returns the whole surface**: 211 names, of
  which 30 are the `must*` variants that report a refusal as a template error
  rather than as a default value. The registry is immutable, so
  `TemplateFunctionRegistry.With` is how a caller adds one function without
  replacing the rest.
- **`SprigFunctions.CreateRenderOptions()` is the one-line setup.** It returns
  render options carrying this registry and `MissingValueBehavior.Null`, which is
  what makes `.missing | default "x"` and `coalesce` work: a value the data does
  not have has to arrive as nil rather than as a diagnostic.
- **`CreateSafeRegistry()` is a retained alias for `CreateRegistry()`.** They
  return the same registry. It exists because the first release shipped it, and
  removing it would be a breaking change for no gain.
- **The families.** Strings and casing, wrapping, splitting and quoting; integer,
  decimal and sequence maths; lists, dictionaries, JSON, defaults, deep
  comparison and reflection; paths, OS paths, URLs, semantic versions, dates and
  durations, environment expansion, DNS, random values, UUIDs, password helpers
  and certificate generation, and the `fail` flow-control helper.
- **Go semantics where they differ from C#.** `encryptAES` zero-pads or truncates
  a password to a 32-byte key and uses CBC with no authentication, because that
  is what the function means. `b64dec` and `b32dec` return Go's
  `illegal base64 data at input byte N` as text rather than throwing. `seq`
  returns a space-separated string where `until` returns a list, because that is
  the difference between the two upstream functions.
- **The engine's limits still apply.** Arguments are rendered through the active
  bounded render context, so output length, depth, total work and cancellation
  bound a compound value a helper was handed.

## What it does not do

- **It does not escape anything.** The output is plain text. A template rendered
  into a page needs
  [Neotales.GoTemplate.Html](../GoTemplate.Html/README.md), and the HTML bridge
  escapes a helper's result for the context it lands in exactly as it escapes a
  literal.
- **It does not make rendering deterministic where Sprig is not.** `now`, `ago`,
  `env`, `expandenv`, `getHostByName`, `uuidv4`, every `rand*` helper, `shuffle`,
  `genPrivateKey` and the certificate generators all reach the host. That is
  Sprig's surface, and the compatibility table says which rows carry it.
- **It does not implement the whole upstream function list.** The names that
  reach outside the process, and the parts of Go's `text/template` this engine
  does not implement, are listed as `Not supported` rows in the compatibility
  table rather than quietly absent.
- **A map value is mutable**, because `set`, `unset` and `merge` mutate their map
  argument the way Go's do. Do not share one map value between two renders that
  can mutate it. Everything else is immutable.
- **A helper is not a boundary.** It is a function over template data, and it can
  read the environment, resolve a name and generate a key. Registering this
  registry makes those reachable from the template; it does not make them safe.
  The engine's own claim, that a template can only call a function the caller
  registered, is the boundary, and registering this registry is the caller
  choosing to widen it.
- **`htpasswd` with a third argument of `sha`** emits a SHA-1 credential, which
  is what an Apache htpasswd file calls that mode and therefore what a template
  written against Sprig has to produce. bcrypt is the default and is what a new
  credential should use.

## Usage

```console
dotnet add package Neotales.Sprig
```

```csharp
using Neotales.GoTemplate;
using Neotales.Sprig;

Template template = Template.Parse(
    "{{ .name | trim | title }} {{ add 2 3 }} {{ .items | join \",\" }}");
TemplateValue data = TemplateValue.Map([
    new("name", TemplateValue.String(" neoenv ")),
    new("items", TemplateValue.ListStrings(["go", "dotnet"])),
]);

Console.WriteLine(template.Render(data, SprigFunctions.CreateRenderOptions()));
// Neoenv 5 go,dotnet
```

```csharp
// The registry on its own, for a caller that sets its own render options.
TemplateFunctionRegistry functions = SprigFunctions.CreateRegistry()
    .With("initialisms", invocation => invocation.RenderArgument(0).ToUpperInvariant());

string text = template.Render(data, new TemplateRenderOptions
{
    Functions = functions,
    MissingValueBehavior = TemplateMissingValueBehavior.Null,
});
```

## Compatibility

Windows, Linux and macOS, no native code. The cryptography is
`Neotales.Crypto` and `Neotales.Crypto.X509` and the version comparison is
`Neotales.Versioning`; a build target refuses any package reference that is not
this repository's own build infrastructure, so a third-party cryptography
package cannot arrive here by accident. Marked trimmable with the trim analyzer
on, and the group's trim and native AOT lane publishes and runs a smoke
application that renders a bcrypt hash, a digest, a version comparison and an
Ed25519 key.

The supported, partial and refused surface, with the test that proves each row,
is in the [compatibility table](../../docs/compatibility.md). The upstream
baseline is the documented Sprig function list; the divergences this
implementation carries are named there rather than hidden.

Part of the `template` group, released with
[Neotales.GoTemplate](../GoTemplate/README.md) and
[Neotales.GoTemplate.Html](../GoTemplate.Html/README.md) under the `template-v`
tag.
