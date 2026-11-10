# Neotales.GoTemplate.Html changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `HtmlTemplate.Parse` analyses the markup once, refuses any action
  that lands in a context the V1 context model does not accept, and rewrites the
  accepted ones to render through an escaping handler. `Render` then produces
  HTML-safe text, and `HtmlTemplateException` with an
  `HtmlTemplateDiagnosticCode` says which element and attribute was refused.
- The accepted contexts: HTML text, quoted and unquoted attribute values, and
  quoted and unquoted URL attributes. Dynamic JavaScript and CSS, event
  handlers, `srcdoc`, `srcset`, object `data`, meta refresh fields and
  namespace declarations are refused at parse time.
- There is deliberately no trusted-content type. A caller who needs one
  sanitises the value before it becomes template data, where the sanitiser is
  the caller's own and the review of it is theirs.
