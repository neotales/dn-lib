# Changelog

All notable changes to `Neotales.Docker.Bake` are recorded here, and this file is
the package's release notes, so it is the text a consumer reads on the package
page before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The bake document parser, moved here from a private library. The public surface
  and the behaviour are unchanged by the move; see the compatibility table for what
  the surface covers and what it deliberately does not.
- `BakePlanParser.Parse`, which reads the JSON form of a bake file into groups and
  targets, rejects HCL by name, and resolves `inherits` including the removal a
  JSON null expresses.
- `BakePlan`, `BakeGroup` and `BakeTarget`, the resolved document as an immutable
  value. A bake target field that is not modelled is ignored rather than refused.
- `ComposeBuildSupport.ExplainGap`, which names the Buildx features an Engine
  `POST /build` path does not reach, so a caller can read the boundary rather than
  find it.
- Tests that cover the resolution rules, the HCL refusal, the four malformed
  document shapes, the unknown inherit and the circular one. No test needs a
  daemon, a network or a BuildKit session.

### Changed

- The target framework moved to `net11.0`.
- Single statement control bodies were given braces, and fields that the source
  held below the members that used them moved to the top of their type. Neither is
  observable from outside the assembly.

### Fixed

- Nothing yet. A behavioural difference from the original found during the move is
  recorded as a ticket rather than changed here, so the first release is the
  original's behaviour and nothing else.
