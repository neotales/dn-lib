# Neotales.Secrets.Keyring changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `Keyring` is the entry point and picks the vault for the
  platform: the Windows credential manager, the macOS keychain, or libsecret on
  Linux. `IKeyring` is the contract it speaks through, so a consumer that needs
  a store this package does not bind can supply one. `KeyringRecord` is what
  `ListSecrets` returns: a service, an account, and the secret when the store
  chose to return it.
- `GetSecret`, `GetSecretAsBytes`, `GetSecretAsChars` and
  `GetSecretAsSecureString` read; `SetSecret` writes in both a string and a byte
  array form; `DeleteSecret` removes; and `IsOsSupported` answers whether there
  is a store to talk to at all.
