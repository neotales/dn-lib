# Neotales.GoTemplate changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `Template.Parse` and `Template.Render` are the whole entry
  point: `TemplateValue` is the typed data model, `TemplateFunctionRegistry`
  is the immutable set of functions a template may call, and
  `TemplateParseOptions` and `TemplateRenderOptions` bound the work.
- The Go grammar this package implements: interpolation, pipelines, `if` with
  an `else`, `with`, `range`, variable declaration and reference, `define` and
  `template`. Actions this package does not implement are refused at parse time
  with a diagnostic naming the source line, rather than at render time.
- Bounded parsing and rendering. The source length and syntax nesting are
  parse limits; the output length, range iterations, function calls, total
  evaluations, rendering depth and cancellation are render limits. The default
  total work limit is a million evaluations, and a named template expansion is
  charged for even when it produces no output, so a fan-out of templates cannot
  cost nothing.
- `Neotales.GoTemplate.Html` escapes for a markup context, which this package
  does not do: `Render` returns plain text and a caller who puts it in a page
  has to escape it.
