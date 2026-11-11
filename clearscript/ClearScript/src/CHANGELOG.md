# Changelog

All notable changes to `Neotales.ClearScript` are recorded here, and this file is
the package's release notes, so it is the text a consumer reads on the package
page before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The compatibility layer, moved here from a prototype in a JavaScript
  repository. The public surface, the embedded JavaScript shim and the behaviour
  are unchanged by the move; see the compatibility table for what the surface
  covers and what it deliberately does not.
- The V8 native engine packages for `linux-x64`, `win-x64`, `osx-arm64` and
  `osx-x64`. The prototype referenced only the managed package, so it could not
  construct an engine on a clean machine.
- Tests that construct an engine and evaluate a script on every platform in the
  matrix, that assert the embedded shim is reachable under the logical name the
  engine looks it up by, and that assert the number of names each `node:*` shim
  exposes against the recorded baseline.

### Changed

- The target framework moved from `net8.0` to `net11.0`.

### Fixed

- Nothing yet. A behavioural difference from the prototype found during the move
  is recorded as a ticket rather than changed here, so the first release is the
  prototype's behaviour and nothing else.
