# Changelog

All notable changes to `Neotales.Resilience.Core` are recorded here, and this file is
the package's release notes, so it is the text a consumer reads on the package page
before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The package, which has not been released before. The surface is the outcome type,
  the pipeline that classifies, retry, timeout, circuit breaking, bulkheads, token
  bucket rate limiting, hedging, fallback, and the named pipeline registry.
- XML documentation on every public and internal member, and a public API baseline
  recording the whole surface. Nothing is released yet, so the shipped baseline is
  empty apart from its nullable marker and the surface is unshipped.
- `DocumentedDefaultsTests`, which asserts each documented default value one at a
  time. A policy that retries too hard looks exactly like one that works until an
  incident, so the defaults are the contract and an initialiser change should be a
  failing test.
- The release gate document beside this file, which is a release requirement rather
  than advice: it names the matrix, the defaults that must not change without a major
  version, and what counts as evidence that a policy still fails as documented.

### Changed

- The target framework moved from `net11.0` in the development tree to `$(Fx)`,
  declared once in `eng/Directory.Build.props` for the whole repository.
- The lock objects in `CircuitBreaker` and `TokenBucketRateLimiter` are
  `System.Threading.Lock` rather than `object`. The lock semantics are identical; the
  type is the one the .NET 11 analyzers require and the one the telemetry class in
  the sibling package already used.

### Fixed

- Nothing. A behavioural difference found during the move is recorded in
  `.agents/findings-retry.md` rather than changed here, so the first release is the
  behaviour that moved and nothing else. Three defects are recorded there with an
  assertion in the tree that skips and names each one.
