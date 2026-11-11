# Changelog

All notable changes to `Neotales.Ssh` are recorded here, and this file is the
package's release notes, so it is the text a consumer reads on the package page
before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The package, which has not been released before. The surface is the SSH
  transport and its packet codecs, key exchange and rekeying, the authentication
  methods, the channel layer, the OpenSSH private key, public key, certificate,
  `authorized_keys`, `known_hosts` and client configuration formats, an agent
  client and server, SFTP, a managed client, a managed server and the proxies
  either end of a connection.
- `SendEnv` and `SetEnv` session environment planning, and the strict environment
  request handling the server side needs to enforce it.
- The release gate document beside this file, which is a release requirement
  rather than advice: it names the matrix a release has to be measured on, the
  security defaults and limits, and what counts as interoperability evidence.

### Changed

- The target framework moved from `net11.0` in the development tree to `$(Fx)`,
  declared once in `eng/Directory.Build.props` for the whole repository.

### Fixed

- Nothing yet. A behavioural difference found during the move is recorded as a
  ticket rather than changed here, so the first release is the behaviour that
  moved and nothing else.
