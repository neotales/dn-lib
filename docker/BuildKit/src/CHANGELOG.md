# Changelog

All notable changes to `Neotales.Docker.BuildKit` are recorded here, and this file
is the package's release notes, so it is the text a consumer reads on the package
page before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The BuildKit session and solve client, moved here from a private library. The
  public surface and the behaviour are unchanged by the move; see the
  compatibility table for what the surface covers and what it deliberately does
  not.
- `BuildKitClient.Connect` and `BuildKitEndpoint.Parse`, which take an explicit
  `buildkitd` address and refuse a `docker-container://` builder unless the caller
  asks for one, because this package does not manage builders.
- `OpenSessionAsync` and the session lifetime: an HTTP/2 connection to
  `Control.Session` with the preface exchanged, the settings frame sent and the
  health checks answered.
- `SolveDockerfileAsync` through the `dockerfile.v0` frontend, with the frontend
  attributes carrying the caller's build options and the platform list encoded the
  way the frontend expects it.
- `BuildKitLocalFiles` over `FileSend.DiffCopy`, including a context larger than
  one HTTP/2 window, and a refusal for a nested path that would escape the
  context.
- Typed cache exports and typed image exports, with `BuildKitExportCapture`
  receiving a docker, oci or tar archive over `FileSend.Wait` and `FileSend.Read`.
- Session secrets, which are carried without being retained or revealed, and an
  SSH mount that relays an agent socket.
- `BuildxBuilderStore`, which reads Buildx instance JSON so a remote `buildkitd`
  can be resolved by name, and reports a builder with another driver rather than
  starting it.
- Tests that cover the wire contract against recorded bytes, the session
  lifecycle, the option encoding and the store. The unit lane needs no daemon; the
  live lane the group manifest declares runs the same shapes against a real
  `buildkitd`.

### Changed

- The target framework moved to `net11.0`.
- `BuildKitClient.OpenSessionAsync` and `SolveDockerfileAsync` are one method each
  with an options object, rather than a pair of overloads. The rules this
  repository builds with refuse an overload group in which more than one member
  carries optional parameters, so the option that varies moved into the object the
  call already has to build.
- Single statement control bodies were given braces, and private static members
  were moved above the instance members that follow them. Neither is observable
  from outside the assembly.

### Removed

- The in-process key agent: `BuildKitSshMount.FromPrivateKeyFile`,
  `FromPrivateKey`, `ServesKeyFile`, `KeyPath` and `CreateAgent`.
  `BuildKitSshMount` now relays an agent socket and nothing else, because
  `Neotales.Ssh` as published in this repository has no key reader and
  `SshPrivateKey` is internal. Recorded as item 1 of
  `.agents/findings-docker-rest.md`; the assertions that named the removed members
  are named skips in `BuildKitKeyAgentKnownDefectsTests` and in
  `BuildKitSshE2ETests`.

### Fixed

- Nothing yet. A behavioural difference from the original found during the move is
  recorded as a finding rather than changed here, so the first release is the
  original's behaviour and nothing else. The one found is the session lifetime:
  disposing a session surfaces the daemon's GOAWAY as an exception out of
  `DisposeAsync`, where `BuildKitSession.Completion` documents that cancellation
  completes successfully. It is item 2 of `.agents/findings-docker-rest.md` and
  the two tests that close a session are named skips rather than a green run.
