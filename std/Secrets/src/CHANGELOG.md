# Neotales.Secrets changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `SecretGenerator` generates a secret from a character set and
  keeps generating until a validator accepts it, `SecretCharacterSets` is the
  named sets, and `ISecretHasher` and `ISecretVerifier` are the contracts a
  consumer implements to store a secret it cannot read back.
- `SecretMasker` masks recorded secret values out of arbitrary text, in either
  direction and with case folded matching, and takes derivative generators for
  secrets stored in another form. `IMask` and `ISecretMasker` are its contracts
  and `NullSecretMasker` is the one that does nothing.
- `Secret<T>` and `ValueSecret<T>` hold a secret in an encrypted pinned buffer
  that is zeroed on dispose, with `SecretExtensions` as the explicit way to get
  the plain value back out.
