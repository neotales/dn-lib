# Neotales.Sprig changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `SprigFunctions.CreateRegistry()` returns the whole registry,
  `CreateRenderOptions()` returns render options carrying it and the Go missing
  value behaviour, and `CreateSafeRegistry()` is a retained alias for the first
  of those.
- 211 registered names, 30 of which are the `must*` variants that report a
  refusal as a template error rather than substituting a default. They cover
  strings and casing, wrapping, splitting and quoting; integer, decimal and
  sequence maths; lists, dictionaries, JSON, defaults, deep comparison and
  reflection; paths, OS paths, URLs, semantic versions, dates and durations,
  environment expansion, DNS, random values, UUIDs, password helpers and
  certificate generation; and the `fail` flow-control helper.
- Go semantics where they differ from C#: a 32-byte zero-padded or truncated
  password key and unauthenticated CBC for `encryptAES` and `decryptAES`, Go's
  `illegal base64 data at input byte N` and base32 equivalent as return values
  rather than exceptions, and the upstream split where `seq` returns a
  space-separated string and `until` returns a list.
- `set`, `unset`, `merge` and `mergeOverwrite` mutate their map argument, which
  is what Go's do. A map value is therefore the one mutable value in the model,
  and the engine's own readme says not to share one between renders that can
  mutate it.
- A supply chain guard in the project file. Every package reference that is not
  this repository's own build infrastructure is refused by a build target, and
  the message names the offending reference.
- A trim and native AOT smoke application under `test/TrimSmoke`, declared in the
  group manifest and published and run by the group's `aot-smoke` lane. It
  renders a bcrypt hash, a SHA-256 digest, a semantic version comparison and an
  Ed25519 private key, which is the four ways this package reaches something a
  trimmer cannot see from a call site.
