# SSH Release Gate

This document is a release requirement rather than advice. Read it before cutting
a release: it names the matrix a release has to be measured on, the security
defaults and limits, and what counts as interoperability evidence. A lane that
could not run is an exclusion with a reason, never a pass.

## Required Matrix

| Suite | Linux | Windows | Gate |
| --- | --- | --- | --- |
| Unit, codec property, malformed-peer, config, key, and SFTP tests | Required | Required | `dotnet test ssh/ssh/Ssh/test` |
| Managed client against OpenSSH (exec, SCP, SFTP, PTY, forwarding, RSA, Ed25519) | Required when Docker is available | Not run | SSH integration tests use Testcontainers and skip when Docker is unavailable |
| OpenSSH and Win32-OpenSSH clients against the managed server | Required | Required | CI fixture required before release |
| Sustained forwarding/SFTP load and memory/handle baseline | Required | Required | CI fixture required before release |

## Security Defaults And Limits

- Host keys are verified unless an application explicitly opts into `acceptAnyHostKey`.
- Managed-server authentication and forwarding default to deny; process execution and SFTP are disabled until explicitly configured.
- SSH packets are bounded, SFTP packets are capped at 16 MiB, server version preambles are capped at 8 KiB, and server handshake/authentication/session timeouts have bounded defaults.
- Config and `known_hosts` file loading is capped at 1 MiB per file; SSH config include depth is capped at 16.
- Encrypted OpenSSH private-key bcrypt work factors are capped at 100,000 rounds to prevent attacker-controlled CPU exhaustion.

## Release Evidence

Record the operating system, OpenSSH/Win32-OpenSSH version, Docker image digest, commands, and passing output in the release record. A skipped Docker test is an environmental exclusion, not evidence that OpenSSH interoperability passed. No release may claim interoperability without the required external-fixture results.

## Regression Sources

- Go `x/crypto/ssh` tests: <https://cs.opensource.google/go/x/crypto/+/master:ssh/> (BSD-3-Clause).
- OpenSSH portable regressions: <https://github.com/openssh/openssh-portable/tree/master/regress> (ISC-style license).
- Win32-OpenSSH regressions: <https://github.com/PowerShell/Win32-OpenSSH/tree/latestw_all/regress> (BSD-3-Clause).

The managed parser regressions cover protocol-boundary behavior from RFC 4253 and SFTP v3. They do not copy upstream test code or fixtures; retain the source and license attribution above when porting an upstream case verbatim.
