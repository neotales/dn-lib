# Neotales.Docker.BuildKit

A client for the Engine's default `docker` driver or an explicit `buildkitd`, in .NET. It opens BuildKit's own session
over HTTP/2, serves the build context through `FileSend`, solves a Dockerfile
through the `dockerfile.v0` frontend, and reads the status stream back.

It does not shell out to `docker buildx`, does not select a Buildx builder, and
does not call the Engine's `POST /build`. `ConnectDocker` upgrades Engine `/grpc`
for control and `/session` for file, secret, and SSH callbacks. `Connect` retains
the standalone TCP and Unix buildkitd path. No daemon is started.

## Install

```bash
dotnet add package Neotales.Docker.BuildKit
```

## Use

```csharp
using Neotales.Docker.BuildKit;
using Neotales.Docker;

using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
var cancellationToken = cancellation.Token;
using var engine = new DockerClientBuilder().Build();
await using var client = BuildKitClient.ConnectDocker(engine);

await using var session = await client.OpenSessionAsync(
    new BuildKitSessionOptions { Files = BuildKitLocalFiles.Dockerfile("FROM scratch\n") },
    cancellationToken);

var solved = await client.SolveDockerfileAsync(
    session, cancellationToken: cancellationToken);

Console.WriteLine(solved.ExporterResponse["containerimage.digest"]);
```

The docker driver defaults to the `moby` exporter, storing the image in that
Engine. Request named `BuildKitImageExport` entries to tag it. Standalone
buildkitd keeps its explicit exporter behavior. `BuildKitSolveOptions` carries
`CacheExports`, `Attestations` (for example `provenance` → `mode=max`), and
`AdditionalContexts` (for example `assets` → `local:assets`; add those files under
the `assets` directory in `BuildKitLocalFiles`). Secret bytes and SSH agent mounts
belong in `BuildKitSessionOptions.Secrets` and `SshMounts`.

Exporter support remains a daemon capability: registry cache and attestations on
the docker driver require the containerd image store, like Buildx. Local cache
directory export needs a content-store provider and is not supplied by this client.

### Requesting image attestations

The same default-driver solve accepts provenance and SBOM requests:

```csharp
var solved = await client.SolveDockerfileAsync(session, new BuildKitSolveOptions
{
    Attestations = new Dictionary<string, string>
    {
        ["provenance"] = "mode=max",
        ["sbom"] = "", // enabled with the frontend's defaults
    },
}, cancellationToken);
```

These are the real `attest:provenance` and `attest:sbom` frontend attributes, not
Engine `POST /build` query parameters. No CLI process is started. An explicit
request does not guarantee that a legacy image store can preserve it; daemon
and exporter failures remain errors. Read local results with
`engine.Images.GetImageAttestationsAsync(image, new() { IncludeStatement = true })`.
After publishing through an image exporter, use the OCI client's
`GetImageAttestationsAsync(repository, reference)` to inspect the registry result.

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
