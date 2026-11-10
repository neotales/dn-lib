# Neotales.DotEnv changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `DotEnvFile` reads dotenv content from a string, a span, a
  stream, a file, a list of files, or any of those asynchronously, and every
  `TryParse` form reports a failure as a `DotEnvResult` rather than an exception.
  `EnvDoc` is the parsed document: it keeps the order, the comments and the
  quoting of the original, so a file can be read, edited and written back with
  only the caller's change in it. `EnvElement`, `EnvVariable`, `EnvComment` and
  `EnvNewline` are the document's parts, and `QuoteStyle` is how a value was
  quoted.
