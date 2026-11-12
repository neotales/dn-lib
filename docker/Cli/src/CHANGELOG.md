# Changelog

## Unreleased

- Import the ndocker tool, in-process unit tests and separate opt-in e2e lane.
- Resolve explicit project references to this tree's Docker, Compose, BuildKit,
  OCI Distribution, Ansi and Sprig libraries; inherit the repository SDK policy.
- Use the default Engine BuildKit driver for image builds.
- Remove configurable external command/URL helpers and refuse SSH endpoints
  rather than starting native ssh.
- Keep daemon e2e tests outside the solution; add one built-apphost help smoke
  check to the unit project.
