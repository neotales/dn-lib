# Neotales.Docker.BuildKit

A client for an explicit `buildkitd`, in .NET. It opens BuildKit's own session
over HTTP/2, serves the build context through `FileSend`, solves a Dockerfile
through the `dockerfile.v0` frontend, and reads the status stream back.

It does not shell out to `docker buildx`, does not select a Buildx builder, and
does not call the Engine's `POST /build`. A build goes to the daemon you name.

## Install

```bash
dotnet add package Neotales.Docker.BuildKit
```

## Use

```csharp
using Neotales.Docker.BuildKit;

var endpoint = BuildKitEndpoint.Parse("tcp://127.0.0.1:1234");
using var client = BuildKitClient.Connect(endpoint);

var info = await client.ProbeAsync(cancellationToken);
Console.WriteLine(info.BuildkitVersion);

var files = new BuildKitLocalFiles();
files.Add("context", "Dockerfile", await File.ReadAllTextAsync("Dockerfile", cancellationToken));

await using var session = await client.OpenSessionAsync(
    new BuildKitSessionOptions { Files = files },
    cancellationToken);

await foreach (var update in client.WatchStatusAsync(session, cancellationToken))
{
    Console.WriteLine(update.Vertex);
}

var solved = await client.SolveDockerfileAsync(
    session,
    new BuildKitSolveOptions { FrontendAttributes = { ImageResolveMode = "ForcePull" } },
    cancellationToken);

Console.WriteLine(solved.Reference);
```

A session is an HTTP/2 connection to `Control.Session`, and it stays open until
you dispose it. The preface is exchanged, the settings frame is sent, and
BuildKit's health checks are answered, so a daemon that thinks the session has
gone away does not cancel the build under you.

### Serving local files

`BuildKitLocalFiles` carries a Dockerfile, a `.dockerignore` and a whole context
directory over `FileSend.DiffCopy`, with the directory and its nested files
described by their stats. A context larger than one HTTP/2 window is written
across windows, and a nested path that would escape the context is refused.

### Typed exports

`BuildKitImageExport` asks for a `docker`, `oci` or `tar` exporter. The archive
arrives over `FileSend.Wait` and `FileSend.Read`; open the session with
`BuildKitExportCapture` so the capture can receive it, and note that a `docker`
exporter cannot carry a multi-platform index, which is refused by name rather than
silently producing a single image.

### SSH mounts

An SSH mount relays an agent socket. Run an agent, point `SSH_AUTH_SOCK` at it, or
name the socket in the mount, and the session forwards it:

```csharp
var options = new BuildKitSessionOptions
{
    SshMounts = [new BuildKitSshMount("default")],
};
```

## What this package is not

- not a Buildx client. `BuildxBuilderStore` reads Buildx instance JSON so a remote
  `buildkitd` can be found by name; it does not create a builder, start one, or
  load an export into an Engine
- not an in-process `ssh-agent`. The key-file mount, which served a private key
  from an agent hosted inside this process, is gone: `Neotales.Ssh` as published in
  this repository has no key reader and `SshPrivateKey` is internal. A caller runs
  an agent and this package forwards its socket, which is the arrangement the
  upstream provider expects anyway. Recorded as item 1 of
  `.agents/findings-docker-rest.md`
- not an Engine client. Loading a solved image into a daemon is
  `Neotales.Docker`'s job
- not a Dockerfile parser. The Dockerfile goes to BuildKit's own frontend

## Compatibility

The [compatibility table](../../docs/compatibility.md) is measured against a dated
BuildKit control API baseline. The rows worth reading before you start are the
`Not supported` ones: the key-file mount, an SSH git context, and the session
lifetime, where disposing a session currently surfaces the daemon's GOAWAY as an
exception (item 2 of `.agents/findings-docker-rest.md`).

## Support

Issues go on the repository's issue tracker. The unit lane runs against an
in-process fake and the live lane the group manifest declares runs against a real
`buildkitd`; a failure in one and not the other is a wire defect and is worth
reporting with both results.

## Licence

MIT. See [LICENSE.md](../../../../LICENSE.md).
