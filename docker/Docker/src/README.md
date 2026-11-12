# Neotales.Docker

A managed client for the Docker Engine API, in .NET. It negotiates the API
version with the daemon, resolves the endpoint the way the Docker CLI does, and
speaks the four transports the Engine needs: a local Unix socket, TCP with TLS, a
Windows named pipe, and `ssh://` through the native OpenSSH process.

It is a client and not a wrapper around one. There is no process to start, no
`docker` on the path, and no state kept between calls that the caller did not ask
for.

## Install

```bash
dotnet add package Neotales.Docker
```

## Use

```csharp
using Neotales.Docker;

using var client = new DockerClientBuilder().Build();

var info = await client.System.InfoAsync(cancellationToken);
Console.WriteLine($"{info.ServerVersion} on {info.OperatingSystem}");

var created = await client.Containers.CreateContainerAsync(
    new CreateContainerParameters
    {
        Image = "alpine:3.22",
        Command = ["sh", "-c", "printf hello; sleep 30"],
    },
    cancellationToken);

await client.Containers.StartContainerAsync(created.Id, cancellationToken: cancellationToken);
```

The builder negotiates the API version once per client, so every call on that
client speaks the version the daemon agreed to. `DOCKER_API_VERSION` turns the
negotiation off, and a daemon with no version in common is refused by name rather
than by a later protocol error.

`Build()` with no argument resolves the endpoint the way the CLI does:
`DOCKER_HOST` first, then `DOCKER_CONTEXT`, then the platform default. The
platform default prefers an existing Docker Desktop socket over the engine CLI
socket on Unix, and uses the named pipe on Windows.

### Single-container flags

The request models send these settings in the Engine's JSON body, not in an
extension bag or command string:

| CLI flag | Engine request field |
| --- | --- |
| `update --cpus`, `--cpu-period`, `--cpu-quota` | `ContainerUpdateParameters.NanoCpus`, `CpuPeriod`, `CpuQuota` |
| `update --cpu-rt-period`, `--cpu-rt-runtime` | `CpuRealtimePeriod`, `CpuRealtimeRuntime` |
| `update --cpuset-cpus`, `--cpuset-mems` | `CpusetCpus`, `CpusetMems` |
| `update --memory-reservation`, `--memory-swap`, `--pids-limit` | `MemoryReservation`, `MemorySwap`, `PidsLimit` |
| `update --restart`, `--blkio-weight` | `RestartPolicy`, `BlkioWeight` |
| per-device IO updates | `BlkioWeightDevice`, `BlkioDeviceReadBps`, `BlkioDeviceWriteBps`, `BlkioDeviceReadIOps`, `BlkioDeviceWriteIOps` |
| `exec -e`, `exec --privileged` | `ExecCreateParameters.Environment` (`Env`), `Privileged` |
| `run --mount`, `run --rm` | `ContainerHostConfig.Mounts`, `AutoRemove` |
| `run --mac-address` | `NetworkingConfig.EndpointsConfig[network].MacAddress` |

Resource updates are top-level fields in `POST /containers/{id}/update`.
Units and sentinel values are explicit in the property comments. Actual resource
support depends on the host OS/cgroup configuration; per-device IO updates need
API 1.55 or newer. Daemon warnings/errors remain visible to the caller. Do not
combine `NanoCpus` with conflicting CPU-period/quota settings.

```csharp
var created = await client.Containers.CreateContainerAsync(new CreateContainerParameters
{
    Image = "my-image:local",
    MacAddress = "02:42:ac:11:00:02",
    HostConfig = new ContainerHostConfig
    {
        AutoRemove = true,
        Mounts = [new ContainerMount
        {
            Type = "volume", Source = "data", Target = "/data",
            VolumeOptions = new ContainerVolumeOptions { NoCopy = true },
        }],
    },
}, cancellationToken);
```

Structured mount options cover binds, volumes (including driver/labels/subpath),
tmpfs (size, numeric permission bits, options), and image subpaths. Bind sources
refer to the **daemon host**, not necessarily the client machine. Existing
`Binds` syntax remains available. `AutoRemove` is daemon-managed removal on exit;
it is not a client-side cleanup callback, and conflicts with restart policies are
left to Engine validation. Nullable booleans preserve explicit false and omit null.

Migration: `CreateContainerParameters.MacAddress` now targets an endpoint instead
of serializing the removed top-level `MacAddress` field that Engine 29 rejects.
With no explicit endpoint it selects `HostConfig.NetworkMode` or the default
`bridge`; with one endpoint it preserves that endpoint's settings. With multiple
endpoints, select a matching network mode or set each endpoint MAC explicitly via
`NetworkingConfiguration`, as Compose does. Shared/host/none modes, ambiguous
selection, and conflicting convenience/endpoint MACs are refused before I/O.
Caller-owned endpoint objects are not mutated.

The wire contracts follow the pinned
[Engine v1.56 specification](https://github.com/moby/moby/blob/20beedbee6f675d25dfa6781d3eef752b1bf8d7d/api/docs/v1.56.yaml).

### Inspecting image attestations

Attestation statements are a separate Engine endpoint, not a field invented on
`ImageInspectResponse`. With API 1.55 or newer and the containerd image store:

```csharp
var attestations = await client.Images.GetImageAttestationsAsync(
    "team/app:latest",
    new ImageAttestationParameters
    {
        PredicateTypes = ["https://slsa.dev/provenance/v0.2", "https://spdx.dev/Document"],
        IncludeStatement = true,
    },
    cancellationToken);
```

Each result exposes its OCI descriptor (including annotations), predicate type,
and lossless `JsonElement` statement. Bodies are absent by default; opt in with
`IncludeStatement`. `Platform` accepts an OCI platform JSON object; omitted means
the daemon's host platform. Predicate types use repeated `type` query parameters.
An image without attestations returns an empty list. The legacy image store's
HTTP 501 and other daemon errors are propagated, not mistaken for an empty list.
This is inspection, not signature verification or validation of provenance claims.

The wire contract is [`ImageAttestations` in the Engine v1.56 API](https://github.com/moby/moby/blob/20beedbee6f675d25dfa6781d3eef752b1bf8d7d/api/docs/v1.56.yaml).
Use `Neotales.Docker.BuildKit` to request attestations on a build and
`Neotales.Oci.Distribution` to inspect the published statements in a registry.

### Attaching, and the streams that need it

`attach` and an interactive `exec` are the two places the Engine hijacks the
connection, and both are supported in every transport:

```csharp
await using var attached = await client.Containers.AttachContainerAsync(
    created.Id,
    new ContainerAttachParameters
    {
        Transport = ContainerAttachTransport.WebSocket,
        Stream = true,
        StandardOutput = true,
    },
    cancellationToken);

var buffer = new byte[128];
var read = await attached.ReadOutputAsync(buffer, cancellationToken);
Console.WriteLine(System.Text.Encoding.UTF8.GetString(buffer, 0, read.Count));
```

A multiplexed stream is split into standard output and standard error for you. A
container started with `tty` produces a raw stream, and that is passed through
rather than demultiplexed, which is what the Engine documents.

### `ssh://`

An `ssh://` endpoint is reached by running the caller's own `ssh`, once per client.
The host key, the identity and every other setting come from the caller's OpenSSH
configuration file:

```csharp
using var client = new DockerClientBuilder()
    .WithEndpoint(new Uri("ssh://build-host"))
    .WithNativeSshConfigurationFile("/srv/build/.ssh/config")
    .Build();
```

## What this package is not

- not a managed SSH client. There was one, and it is gone: `Neotales.Ssh` as
  published in this repository carries the formats, the options and the agent
  protocol, and no client that opens a connection. `ssh://` uses the native
  OpenSSH process, which is what a Docker context named for an SSH host does
  anyway. The gap is item 1 of `.agents/findings-docker-rest.md` and has a
  `Not supported` row in the compatibility table
- not the Compose document, and not Bake. Both are separate packages in this
  group, and both run on this client
- not a Docker context manager for the CLI. It reads `~/.docker/config.json` and
  `~/.docker/contexts` so it can authenticate and resolve an endpoint, and it does
  not rewrite the CLI's own state
- not a Swarm client in the sense of a scheduler. It speaks the Swarm endpoints,
  including the typed `grpc://` ones, because the Engine exposes them

## Compatibility

The [compatibility table](../../docs/compatibility.md) is measured against a dated
Engine API baseline, and every `Supported` row names the test that proves it. The
rows that are `Not supported` are the ones worth reading before you start: the
managed SSH backend, and a `ProxyCommand` route, which is `ssh`'s to honour rather
than this client's.

## Support

Issues go on the repository's issue tracker. A defect in this package's own
behaviour is welcome with a failing test attached; a question about the Engine's
behaviour is welcome too, and the answer will usually be a link to the API
reference.

## Licence

MIT. See [LICENSE.md](../../../../LICENSE.md).
