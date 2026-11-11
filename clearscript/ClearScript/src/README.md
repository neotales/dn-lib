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
them and to document the one line a consumer adds for their platform. Which way
this goes is a decision, recorded in the compatibility table.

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

## What is supported, and what is not

This is a subset, not a node implementation. The
[compatibility table](../../docs/compatibility.md) is measured against a dated
baseline, and every `Supported` row names the test that proves it. The short
version:

- the `node:*` modules are subsets, and anything missing fails loudly rather than
  silently
- there is no foreign function interface, so the modules that need one report
  themselves unavailable, which is what their availability predicates promise
- timers are cooperative, not wall-clock: `setTimeout` callbacks run in
  registration order as the promise queue drains, and `setInterval` fires once
- `stat` on Unix is a real `stat(2)` call, so `uid`, `gid`, `ino`, `dev` and the
  nanosecond timestamps are real values, and `ino` is what makes hard link
  identity work. On Windows the Unix fields stay `-1`.

## Known considerations for a long running host

The engine owns a `V8Runtime`, and runtime ownership and finalisation behaviour
has changed across ClearScript versions. A host that runs this for a long time
should watch its memory. This is noted rather than asserted: the repository has
no long running host test, so nobody here has the evidence to promise anything
about it.

## Licence

MIT, with the ClearScript and V8 licences applying to the engine this package
depends on. See [LICENSE.md](../../../../LICENSE.md) for this package and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for the engine.
