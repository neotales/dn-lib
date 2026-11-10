# Neotales.GoTemplate.Html

Context-aware HTML rendering on top of the Go template engine. It is a separate
package from the engine on purpose: plain text output and HTML-safe output are
different contracts, and one type that did both would eventually be used for the
wrong one.

## What it does

- **`HtmlTemplate.Parse` analyses the markup, it does not just wrap the
  template.** It reads the source once, decides the context of every action, and
  then *rewrites* the accepted actions to call an escaping handler for the
  context they landed in. What the engine renders is the rewritten source, and
  there is no action left in it that renders unescaped. Forgetting to escape is
  not a mistake this API lets you make.
- **Five contexts are accepted**: HTML text, a quoted attribute value, an
  unquoted attribute value, a quoted URL attribute, and an unquoted URL
  attribute. Everything else is refused at parse time, with a diagnostic naming
  the element and the attribute. Dynamic JavaScript, dynamic CSS, event handler
  attributes, `srcdoc`, `srcset`, object `data`, meta refresh fields and
  namespace declarations are all in that set.
- **URL attributes are filtered**, not just escaped. The scheme is checked, so a
  value of `javascript:` in an `href` is refused, and the check is not fooled by
  an earlier delimiter or by whitespace before the `=`.
- **Attribute names are allow-listed.** The `aria-` and `data-` prefixes, plus a
  named list of ordinary attributes. An attribute that is not on the list fails
  closed, so a new attribute in a template is a refusal rather than a guess.
- **Context is preserved through named templates and branches.** A template
  invoked from an attribute escapes for an attribute, not for the text the
  template was written in.
- **The engine's limits survive.** The output length, the work limit, the depth
  limit and cancellation all still apply, including while an escape argument is
  being rendered, and the source limit is applied before the handlers are
  injected rather than after.
- **A diagnostic names the line you wrote.** The transform changes the source, so
  every span is mapped back to the caller's own line, for a parse failure and a
  render failure alike.

## What it does not do

- **It has no trusted-content bypass.** There is no type that marks a value as
  already escaped, and the test project asserts that the public surface contains
  no such type. A caller who needs one sanitises the value before it becomes
  template data, where the sanitiser is visible and reviewable.
- It does not sanitise the markup the caller wrote. A template containing an
  attribute the analyzer does not recognise is refused; a template that is
  entirely static is the caller's markup and is their responsibility.
- It does not render a raw text element's contents. A `script` or `style` body is
  recognised at HTML tokenization boundaries, and an action inside one is refused
  rather than escaped into a context where escaping means nothing.
- It is not a full HTML parser and not an HTML sanitiser. It reads enough
  structure to place an action, and refuses what it cannot place.
- It does not replace the engine's rendering. `Neotales.GoTemplate` is still the
  thing that parses and renders; this package decides what each value becomes
  before that happens.

## Usage

```csharp
using Neotales.GoTemplate;
using Neotales.GoTemplate.Html;

HtmlTemplate template = HtmlTemplate.Parse("<a href=\"{{ .url }}\">open</a>");
TemplateValue data = TemplateValue.Map([
    new("url", TemplateValue.String("https://example.test/?q=neo&lang=en")),
]);

Console.WriteLine(template.Render(data));
// <a href="https://example.test/?q=neo&amp;lang=en">open</a>
```

```csharp
// A context this package does not accept is a parse failure, not a rendering
// that surprises you later.
try
{
    HtmlTemplate.Parse("<a href=\"{{ .url }}\" onclick=\"{{ .handler }}\">x</a>");
}
catch (HtmlTemplateException failure)
{
    Console.WriteLine(failure.Code);              // which analysis failed
    Console.WriteLine(failure.Diagnostic.Span);   // where, in your source
}
```

```csharp
// Your own functions are composed with the escaping handlers, and their
// results are escaped like any other value.
TemplateFunctionRegistry functions = TemplateFunctionRegistry.Empty
    .With("shout", invocation => TemplateValue.String("HI"));

string html = HtmlTemplate.Parse("<p>{{ .name | shout }}</p>")
    .Render(data, new TemplateRenderOptions { Functions = functions });
```

## Compatibility

Windows, Linux and macOS, no native code, no third party dependency. Marked
trimmable with the trim analyzer on, because it is the engine it wraps.

The supported and refused contexts, with the test that proves each row, are in
the [compatibility table](../../docs/compatibility.md).

Part of the `template` group, released with
[Neotales.GoTemplate](../GoTemplate/README.md) under the `template-v` tag.
