# Changelog

All notable changes to `Neotales.Extensions.Resilience.Http` are recorded here, and
this file is the package's release notes, so it is the text a consumer reads on the
package page before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The package, which has not been released before. The surface is
  `AddResilienceHttpClient`, in both its forms, and the handler it registers.
- XML documentation on every public and internal member, including the internal
  handler, and a public API baseline recording the whole surface. The handler is
  internal because a caller registers the client rather than the handler: the chain
  position and the pipeline name are the type's decision.
- The release gate document beside this file, which is a release requirement rather
  than advice.

### Changed

- The target framework moved from `net11.0` in the development tree to `$(Fx)`,
  declared once in `eng/Directory.Build.props` for the whole repository.
- Both package dependencies are project references rather than package references,
  because all three packages are in the same group and release together.

### Fixed

- Nothing. A behavioural difference found during the move is recorded in
  `.agents/findings-retry.md` rather than changed here.
