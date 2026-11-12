# Neotales.Docker.Compose

## Local apply field preservation

`ComposeResolver` merges `extends` before service/profile selection, including
local `extends.file` chains. Child maps override parent keys, command/entrypoint
lists replace rather than append, and mount targets identify overridden mounts.
Cycles, missing parents, and unreadable/remote parent files are errors that prevent
planning. Referenced services do not implicitly import their top-level resources;
declare those networks, secrets, and configs in the application file.

Local apply now uses these resolved fields rather than retaining them only as
document syntax:

- File-backed secrets/configs become read-only bind mounts. Secret defaults are
  `/run/secrets/<source>`; config defaults are `/<source>`. Relative source files
  resolve against their Compose file. File sources retain their host permissions,
  as in Compose's file-bind implementation; uid/gid/mode overrides are diagnosed.
- `deploy.resources` CPU/memory/PID limits, memory reservations, and device
  reservations populate `HostConfig`. Conflicting service-level values are
  rejected. CPU reservations remain in the typed model: local Engine HostConfig
  has no CPU-reservation field, unlike Swarm.
- `use_api_socket` adds a read/write bind at `/var/run/docker.sock`. A real local
  Unix Engine client supplies the source path; other transports/custom engines
  need `ComposeExecutionOptions.ApiSocketPath`. This remains subject to
  `ComposePlanPolicy.AllowDockerSocketMounts`. It grants daemon authority; Docker
  credential files are not automatically mounted.
- MAC addresses go in create-time `NetworkingConfig.EndpointsConfig`, not the
  removed Engine 29 `Config.MacAddress` field. Network-specific MACs are kept; a
  service-level MAC goes to its highest-priority network. Host/none/shared-container
  network modes cannot take endpoint MACs and are refused.
- Inherited `build.secrets` and `build.ssh` remain on the build request and use the
  default-driver BuildKit path below.

`ComposeExecutionOptions.MaterializationPolicy` controls material sources. By
default, referenced file secrets/configs within the Compose file's directory are
allowed, and environment sources are not read. To use env-backed material, supply
its values in the policy's explicit `Environment` map. The existing materializer
is used for file, env, and inline-content sources; external/engine-only materials
are refused rather than silently omitted from a local container.

Env/content mounts are staged in a private project directory under local
application data, or `MaterialDirectory` when supplied. They remain available for
container restarts until `DownAsync` removes the last project container. Source
files are never deleted. Symlink material paths are refused. Local material binds
also participate in the plan's host-path policy. Cancellation or partial apply
does not erase files that running containers might still need; finish with down.

## Default-driver builds

`new DockerComposeBuildKitBuilder(engine)` uses the default Engine docker driver;
the constructor taking `BuildKitEndpoint` still targets a separate buildkitd.
`DockerComposeBuilder.CreateRequest(project, service)` retains build secrets, SSH
mounts, cache exporters, provenance/SBOM, and additional contexts. Secret sources
are read at build time; caller-supplied secret/SSH/cache options take precedence.
SSH mounts forward an existing agent, not private key files. Local extra contexts
and file-backed secrets must pass the same approved-root policy as the main context.

Use `BuildAsync(request, policy)` to build only, or
`ApplyWithBuildAsync(project, policy, cancellationToken)` for `up --build` on the
resolved project. The latter builds in dependency order, supplies default image
tags for build-only services, then calls local apply without pulling over the
built images. Neither operation shells out or starts a daemon. The old
`DockerComposeBuilder` POST `/build` path remains available and rejects advanced
settings rather than silently discarding them.

The Compose document, in .NET, as far as a caller can act on it. It parses a
compose file, merges the files and the `include` graph, interpolates the values
you supply, expands every short form the specification defines, and hands back a
resolved project whose fields are the Engine's own shapes.

It is not a CLI and it does not shell out to `docker compose`. It also does not
model every field the specification has: a field outside the model is preserved as
syntax where there is somewhere to keep it, and diagnosed where there is not, so
you can see what was dropped rather than finding out from a missing label.

## Install

```bash
dotnet add package Neotales.Docker.Compose
```

## Use

```csharp
using Neotales.Docker.Compose;

var builder = new ComposeAppBuilder()
    .WithProjectDirectory("/srv/app")
    .AddProfile("production");

var document = builder.BuildDocument();
await using var app = builder.BuildLocal();

await app.ApplyAsync(cancellationToken);
await app.StartAsync(cancellationToken);
```

A profile is a filter, not a mode: only the services in an active profile survive
resolution, and an explicit service selection overrides it. A name the project does
not declare is an error rather than a no-op, because a typo in a deployment script
should not quietly deploy less than you wrote.

### A plan, before anything runs

The planner produces an ordered set of Engine operations without contacting a
daemon, and every operation passes a policy first:

```csharp
var plan = ComposePlanner.Create(project, new ComposePlanOptions
{
    IncludeDownOperations = true,
    Policy = new ComposePlanPolicy { AllowPublishedPorts = true },
});

foreach (var operation in plan.Operations)
{
    Console.WriteLine($"{operation.Kind} {operation.ResourceName}");
}
```

The default policy refuses a bind mount that reaches outside the project, a mount
of the Docker socket, a privileged service, a host device, a published host port
and a `pre_start` hook — each with a code, so a refusal is something a caller can
report rather than something it has to infer. Each is an opt-in field on
`ComposePlanPolicy`.

### A config or a secret

Material for a Swarm config or a secret is read only from what your policy allows:

```csharp
var policy = new ComposeMaterializationPolicy
{
    ApprovedRoots = ["/srv/app/config"],
    Environment = new Dictionary<string, string?> { ["CERT_PASSWORD"] = null },
    AllowLocalSecrets = true,
    ExternalResourceExists = (resource, kind, token) => Task.FromResult(true),
};
```

A policy that denies everything is the default, so an unset policy never widens
what a deploy may read. The value itself is never exposed in a diagnostic.

### A Swarm stack

`BuildStack` deploys a Compose 3 stack through the Swarm API and never initialises
the host Swarm. Networks, configs and secrets are created before the services, an
existing service is updated in place from the version the engine reported, and
pruning removes only the services this stack created.

The opt-in is explicit, because the same document can mean two things:

```csharp
var options = new ComposeSwarmExecutionOptions
{
    Enabled = true,
    MaterializationPolicy = policy,
};

await using var stack = builder.BuildStack(capabilities, options);
```

### A go-template file, and a published artifact

A `compose.gotmpl` file is rendered with your values and the dotenv document
before it is parsed, so a template that the CLI would run is run here too. A
resolved project can be published as an OCI artifact: the digests are computed
once, the manifest names them, and every digest is re-verified after a registry
round trip.

### Remote includes and publish compatibility

`ComposeResolver.ResolveAsync(documents, options, cancellationToken)` fetches
`oci://registry/repository:tag` (or `@sha256:digest`) includes through
`Neotales.Oci.Distribution`. An omitted tag means `latest`. Git includes use the
installed `git` binary, for example `https://example.invalid/project.git#ref:subdir`.
The synchronous `Resolve` entry point supports the same sources.

`ComposeResolveOptions.RemoteIncludes` supplies a resolver-owned registry client
factory, registry/repository/digest policy, an optional git repository allow-list,
and a cache directory. Defaults allow tags and supported git transports; restrict
these policies when resolving untrusted documents. Default registry clients use
HTTPS and a 16 MiB response limit. Remote local-file references cannot escape
their fetched directory or traverse symlinks; include depth is limited to 32.
Git runs without interactive prompts or hooks, with a two-minute deadline per
command; cancellation terminates the process tree. Git output is withheld from
errors because it may contain credentials.

Fetched sources persist under the OS user cache in `neotales/compose/includes`
(or the supplied directory). Keep them while builds or containers reference
their files. Successful fetches are not rolled back by later resolution errors;
callers own cache cleanup after those consumers have finished.

Publishing now uses Docker Compose's layout rather than the former Neotales
config/source-tar format:

- OCI manifest: `application/vnd.oci.image.manifest.v1+json`.
- Artifact type: `application/vnd.docker.compose.project`.
- Config: `{}` with `application/vnd.oci.empty.v1+json` (inline descriptor data).
- Source layer: raw Compose YAML, `application/vnd.docker.compose.file+yaml`,
  annotated `com.docker.compose.file=compose.yaml`; there is no tar archive.

The writer emits retained resolved source as typed JSON (valid YAML 1.2), not the
executor's diagnostic config representation. Projects modified after resolution
must be resolved again before publishing. Literal dollars are escaped so a
consumer does not interpolate the already resolved values again. The conservative publish safety profile
still refuses host binds, builds, secrets, sensitive environment/labels, socket
exposure, and unresolved env/label files.

The reader also accepts Docker's OCI 1.0 config identity
`application/vnd.docker.compose.config.empty.v1+json`, ordered override files,
`com.docker.compose.extends` auxiliary files, and
`application/vnd.docker.compose.envfile` layers. `Verify` now returns the primary
Compose **layer** bytes, not the empty config bytes. The old Neotales wire format
is no longer accepted; regenerate those artifacts from source. `Resolve` on the
verifier materializes auxiliary files into the retained cache too.

Wire-format sources: [Docker's OCI guide](https://docs.docker.com/compose/how-tos/oci-artifact/),
[Compose include specification](https://github.com/compose-spec/compose-spec/blob/main/14-include.md),
and Docker Compose's [publisher](https://github.com/docker/compose/blob/main/internal/oci/push.go)
and [reader](https://github.com/docker/compose/blob/main/pkg/remote/oci.go).

## What this package is not

- not the `docker compose` CLI. Git remote includes invoke `git`, not Compose;
  the library does not read the CLI's
  own state, and a document with a `${VAR:-cmd}` substitution is only substituted
  when you enable it
- not a YAML library. The document grammar is the Compose specification's: the
  merge key, the `!reset` and `!override` tags, and the value rules the
  specification layers on top of YAML
- not a Swarm scheduler. It speaks the Swarm endpoints, and a local run is bounded
  by the Engine's own limits rather than by a scheduler, so `deploy.placement` and
  `deploy.update_config` are carried as syntax and not acted on

## Compatibility

The [compatibility table](../../docs/compatibility.md) is measured against a dated
Compose specification commit, and every `Supported` row names the test that proves
it. Read the `Partial` rows first: `deploy.resources` on a local run and
`develop.watch` are partial, and the Notes column says exactly what is missing.

## Support

Issues go on the repository's issue tracker. A defect in this package's own
behaviour is welcome with a failing test attached. A Compose file the CLI accepts
and this package refuses is also welcome, and the diagnostic says which rule
refused it.

## Licence

MIT. See [LICENSE.md](../../../../LICENSE.md).
