# Changelog

All notable changes to `Neotales.Resilience.Http` are recorded here, and this file is
the package's release notes, so it is the text a consumer reads on the package page
before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The package, which has not been released before. The surface is the response
  classifier, the bounded `Retry-After` reader, and the client that retries a request
  through a named policy and refuses to repeat one that is not safe to repeat.
- `Is_idempotent_covers_the_six_methods_rfc_9110_defines`, which asserts the
  idempotent method set one method at a time. The set is a default rather than a
  setting, so a change to it should be a failing test rather than a behaviour nobody
  notices.
- XML documentation on every public and internal member, and a public API baseline
  recording the whole surface.
- The release gate document beside this file, which is a release requirement rather
  than advice.

### Changed

- The target framework moved from `net11.0` in the development tree to `$(Fx)`,
  declared once in `eng/Directory.Build.props` for the whole repository.
- The dependency on the core package is a project reference rather than a package
  reference, because the two are in the same group and release together.

### Fixed

- Nothing. A behavioural difference found during the move is recorded in
  `.agents/findings-retry.md` rather than changed here.
