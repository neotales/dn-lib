# Changelog

All notable changes to `Neotales.Docker` are recorded here, and this file is the
package's release notes, so it is the text a consumer reads on the package page
before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The Engine API client, moved here from a private library. The public surface and
  the behaviour are unchanged by the move; see the compatibility table for what the
  surface covers and what it deliberately does not.
- `DockerClientBuilder`, which negotiates the API version with the daemon once per
  client and resolves the endpoint from `DOCKER_HOST`, `DOCKER_CONTEXT` and the
  platform default in that order.
- Every Engine operation family the client speaks: containers, images, networks,
  volumes, configs, secrets, exec, plugins, tasks, distribution, system, Swarm, and
  the generic inspect endpoints for anything not modelled.
- Four transports: a local Unix socket, TCP with TLS, a Windows named pipe, and
  `ssh://` through the native OpenSSH process. Attach and exec hijacking work in
  all of them, over a transport-neutral RFC 6455 stream.
- `DockerContextStore` and `DockerConfigCredentials`, so an endpoint's TLS material
  and a registry credential resolve the way the CLI resolves them, including a
  configured credential helper.
- Tests that cover endpoint resolution, the negotiation rules, every operation
  family's paths and payloads, the attach and exec stream shapes, the Docker
  config and the context store. A daemon lane is declared by the group manifest
  and runs the same tests against a real daemon.

### Changed

- The target framework moved to `net11.0`.
- Single statement control bodies were given braces, and private static members
  were moved above the instance members that follow them. Neither is observable
  from outside the assembly.

### Removed

- The managed SSH transport: `DockerSshTransportBackend`, `SshTransportBackend`,
  `ManagedSshClientConfig`, `ManagedSshPasswordProvider`,
  `DockerClientBuilder.WithSshTransport`, `ResolveManagedSshConnection`,
  `ConnectManagedSshAsync`, `ManagedSshDuplexStream` and
  `DockerManagedSshConnection`. `Neotales.Ssh` as published in this repository
  carries the formats, the options and the agent protocol and no client that opens
  a connection, so the members that used it could not be carried across. An
  `ssh://` endpoint uses the native OpenSSH process. Recorded as item 1 of
  `.agents/findings-docker-rest.md`; the assertions that named the removed members
  are named skips in `DockerClientBuilderKnownDefectsTests` and in
  `DockerIntegrationTests`.

### Fixed

- Nothing yet. A behavioural difference from the original found during the move is
  recorded as a finding rather than changed here, so the first release is the
  original's behaviour and nothing else.
