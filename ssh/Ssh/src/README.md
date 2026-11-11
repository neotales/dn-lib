# Neotales.Ssh

A managed SSH implementation for .NET: the transport, the OpenSSH formats around
it, a client, a server, and SFTP.

## What it does

- **Transport.** RFC 4253 connection setup, the binary packet protocol, the
  version exchange, the disconnect handling, and bounded reads. Every packet
  field is length checked before it is read, so a malformed peer produces a
  `FormatException` rather than an allocation the peer chose.
- **Key exchange.** curve25519-sha256, curve25519-sha256@libssh.org,
  ecdh-sha2-nistp256/384/521, diffie-hellman-group14-sha256 and
  diffie-hellman-group16-sha512, with rekeying driven by a byte count, a time or
  an application request, and the strict key exchange flag from OpenSSH.
- **Authentication.** password, public key, keyboard-interactive, hostbased, and
  the SSH agent, plus the FIDO/U2F and security key provider surface.
- **Channels.** session channels with exec, shell, subsystem, PTY, agent
  forwarding and direct-tcpip, and the port forwarding on both sides of a
  connection.
- **The OpenSSH formats.** private keys in the `openssh-key-v1` container and the
  PEM containers, public keys, certificates, `authorized_keys` lines,
  `known_hosts` files and the client configuration grammar including `Include`,
  `Match` and the first obtained value of a repeated keyword.
- **Session environment planning.** Go-style `SendEnv` pattern selection from the
  process environment, `SetEnv` fixed entries, per-session overrides, and strict
  request handling on the server side.
- **SFTP.** version 3, over a session channel.
- **The managed server.** a listener, an authenticator, a session policy, and a
  forwarding policy, so a service can be an ssh target rather than only an ssh
  client.

## What it does not do

- It is not a command line `ssh`. It does not shell out to an OpenSSH binary and
  it does not parse a terminal the way a console application does.
- It is not a `scp` client. SFTP is implemented; the classic remote copy that
  runs a local `scp` against a remote `scp` is not.
- It is not an agent for a desktop keyring. The agent client and the agent server
  speak the agent protocol; the storage behind the keyring server is the
  caller's.
- Host key verification is on unless an application explicitly opts out of it.
  Nothing here accepts an unknown host key by default.

## Install

```bash
dotnet add package Neotales.Ssh
```

The package targets `net11.0` and depends on `Neotales.Core` and
`Neotales.Crypto`.

## Usage

Go-style session environment planning, which is the part of the surface with the
most behaviour of its own:

```csharp
using Neotales.Ssh;

var config = new SshClientConfig(
    sendEnv: ["LANG", "LC_*", "APP_*", "-APP_TOKEN"],
    setEnv: new Dictionary<string, string> { ["APP_ENV"] = "prod" },
    strictEnv: false);

var plan = SshEnvironmentPlanner.BuildPlan(
    config,
    new SshSessionOptions(env: new Dictionary<string, string> { ["APP_ENV"] = "override" }));

foreach (var kv in plan.Variables)
{
    Console.WriteLine($"{kv.Key}={kv.Value}");
}
```

A `-` prefix removes a previously accepted pattern, and a per-session `env`
overrides a value the plan would otherwise have sent.

## Limits

These are the bounds a hostile peer could otherwise choose, and they are
asserted by the tests rather than left to the reader:

| Limit | Value |
| --- | --- |
| SFTP packet | 16 MiB |
| server version preamble | 8 KiB |
| `ssh_config` and `known_hosts` file | 1 MiB |
| config `Include` depth | 16 |
| encrypted private key bcrypt rounds | 100,000 |

## Compatibility

The protocol, the file formats and the configuration grammar are other people's
specifications, so what is implemented and what proves it is written down in
[`../docs/compatibility.md`](../docs/compatibility.md). A row with no test behind
it is `Partial`, and a test that skips for want of a daemon is an exclusion
rather than evidence.

## Release gate

[`RELEASE-GATE.md`](RELEASE-GATE.md) is a release requirement, not advice. It
names the matrix a release has to be measured on, the security defaults, and
what counts as interoperability evidence in both directions.

## Licence

MIT.
