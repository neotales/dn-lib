# Neotales.ClearScript

A .NET compatibility layer that runs JavaScript and TypeScript bundles on
ClearScript's V8 engine, so a bundle written for a node runtime runs unchanged
inside a .NET application.

It injects the host primitives a bundle probes for at runtime: `process`,
`process.env`, the `node:*` module surface those modules actually resolve,
`console`, `TextEncoder`, `TextDecoder`, `crypto.getRandomValues`,
`crypto.subtle`, and cooperative timers. Anything the engine already provides is
left in place.

## Install

```bash
dotnet add package Neotales.ClearScript
```

## The native engine

`Microsoft.ClearScript.V8` does not contain the V8 engine. It ships as one
package per runtime identifier, and a project that references only the managed
package restores, builds, and then throws a `TypeLoadException` the first time an
engine is constructed.

This package references the natives for the four identifiers its CI proves:

| Runtime identifier | Package |
| --- | --- |
| `linux-x64` | `Microsoft.ClearScript.V8.Native.linux-x64` |
| `win-x64` | `Microsoft.ClearScript.V8.Native.win-x64` |
| `osx-arm64` | `Microsoft.ClearScript.V8.Native.osx-arm64` |
| `osx-x64` | `Microsoft.ClearScript.V8.Native.osx-x64` |

Referencing all four keeps the published package usable on every platform in the
matrix without a line of consumer setup, at the cost of package size. The
alternative, which a consumer may prefer, is for this package to reference none of
them and to document the one line a consumer adds for their platform. This package
takes the first option.

## Use

```csharp
using Neotales.ClearScript;

await using var engine = NeotalesScriptEngine.Create(new NeotalesEngineOptions
{
    Args = args,
    WorkingDirectory = bundleDirectory,
});

await engine.RunFileAsync(bundlePath);
var report = engine.ReadReport();
```

## How a bundle runs

ClearScript evaluates a classic script, not a module, so a bundle cannot use
top-level `await`. The layer handles that without a module loader:

1. The host objects are added to the engine.
2. An embedded JavaScript shim builds `process`, the `node:*` shims, `console`,
   the encoding globals, and `crypto`.
3. The bundle runs as a script.
4. If the bundle assigned a promise to `globalThis.__neotalesPromise`, the host
   awaits it before reading the report.
5. Cooperative timers are drained, so a `setTimeout` callback a bundle
   scheduled has run by the time the report is read.

## Host objects, and the names they expose

The engine adds seven host objects to the script global. There is one per area, and
they are the layer the shim is built from:

| Global | .NET type | What it carries |
| --- | --- | --- |
| `__neotalesSystem` | `NeotalesSystem` | Platform metadata, paths, and process identity |
| `__neotalesEnvironment` | `NeotalesEnvironment` | The real process environment |
| `__neotalesFileSystem` | `NeotalesFileSystem` | Filesystem operations and their results |
| `__neotalesChildProcess` | `NeotalesChildProcess` | Synchronous child process launches |
| `__neotalesCrypto` | `NeotalesCrypto` | Random bytes, UUIDs, AES-GCM, and digests |
| `__neotalesStdout` | `NeotalesStandardStream` | Standard output |
| `__neotalesStderr` | `NeotalesStandardStream` | Standard error |

Every member of these objects, and of the result objects they return, is exposed to
JavaScript in camelCase: the .NET name with its first character lowercased and the
rest unchanged. `GetRandomValues` is `getRandomValues`, `NewLine` is `newLine`, and
`EUid` is `eUid`. The .NET surface is not renamed, so C# keeps its PascalCase names
and only the script-facing name changes.

There is one working name per member. The camelCase spelling is the only name the
engine answers to; the PascalCase spelling is not a second name for the same member.
The rule is applied once, in `ScriptMemberNames`, through ClearScript's
`CustomAttributeLoader`, rather than member by member, so a member added later
follows the same rule without a second decision.

A bundle is expected to use the shimmed surfaces — `process`, `process.env`, `fs`,
`fs/promises`, `crypto`, and `console` — rather than these host objects directly. The
objects are the layer underneath the shim, and their member names are this package's
business rather than a promise a bundle should build on.

## What is supported, and what is not

This is a subset, not a node implementation. What a bundle can rely on:

- `process`: `env`, `argv`, `platform`, `arch`, `pid`, `ppid`, `execPath`, `cwd`,
  `chdir`, `uptime`, `hrtime`, `getuid`, `geteuid`, `getgid`, `getegid`, `exit`
  with `exitCode`, `nextTick`, and the listener methods as no-ops. Standard input is
  not readable.
- `fs` and `fs/promises`: file and directory content and metadata, directory
  iteration, links, permissions, ownership, timestamps, open handles, and the
  `constants` table.
- `node:path` and `node:os`: the parts a bundle actually uses — joining,
  normalising, resolving and parsing paths, plus platform, architecture, host name,
  home and temporary directories, end of line, and uptime.
- `node:crypto`: `getRandomValues`, `randomUUID`, `randomBytes`, `randomFillSync`,
  and a `subtle` subset of `importKey`, `encrypt`, `decrypt` and `digest` for
  AES-GCM and SHA-1, SHA-256, SHA-384 and SHA-512.
- `node:child_process`: synchronous launches only — `spawnSync`, `execSync`,
  `execFileSync`, and the callback forms of `exec` and `execFile` — when the host
  supplies the object.
- `node:buffer`, `node:module`, `node:tty`, `console`, `TextEncoder`, `TextDecoder`,
  `btoa`, `atob`, and the cooperative timer functions.

What a bundle cannot rely on:

- the `node:*` modules are subsets, and anything missing fails loudly rather than
  silently. The number of names each measured module exposes is recorded and
  asserted in `ModuleExportCountTests`.
- there is no foreign function interface, so the modules that need one report
  themselves unavailable, which is what their availability predicates promise
- timers are cooperative, not wall-clock: `setTimeout` callbacks run in
  registration order as the promise queue drains, and `setInterval` fires once
- `util.inspect` is not provided, and the node stream adapters throw rather than
  returning something that looks close enough
- `stat` on Unix is a real `stat(2)` call, so `uid`, `gid`, `ino`, `dev` and the
  nanosecond timestamps are real values, and `ino` is what makes hard link
  identity work. On Windows the Unix fields stay `-1`. `nlink`, `rdev`, `blksize`
  and `blocks` are `-1` on every platform, because the host does not read them.

## Known considerations for a long running host

The engine owns a `V8Runtime`, and runtime ownership and finalisation behaviour
has changed across ClearScript versions. A host that runs this for a long time
should watch its memory. This is noted rather than asserted: the repository has
no long running host test, so nobody here has the evidence to promise anything
about it.

## Licence

MIT, with the ClearScript and V8 licences applying to the engine this package
depends on. See [LICENSE.md](../../../LICENSE.md) for this package and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for the engine.
