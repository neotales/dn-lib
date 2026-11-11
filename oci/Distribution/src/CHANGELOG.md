# Changelog

All notable changes to `Neotales.Oci.Distribution` are recorded here, and this
file is the package's release notes, so it is the text a consumer reads on the
package page before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The registry client, moved here from a private library. The public surface and
  the behaviour are unchanged by the move; see the compatibility table for what the
  surface covers and what it deliberately does not.
- `OciDistributionClient`, covering blob upload, manifest publication, manifest
  read and blob read, with progress reporting and the bearer token challenge.
- `OciImageIndexBuilder`, which composes deterministic image index bytes and
  refuses a descriptor that is not an OCI image manifest.
- Tests that run against a recording `HttpMessageHandler`, so the paths, the
  credentials, the digest verification and the challenge replay are all asserted
  without a registry.

### Changed

- The target framework moved to `net11.0`.
- Fields that the source held below the members that used them moved to the top of
  their type, and the single line control bodies were given braces. Neither is
  observable from outside the assembly.

### Fixed

- Nothing yet. A behavioural difference from the original found during the move is
  recorded as a ticket rather than changed here, so the first release is the
  original's behaviour and nothing else.
