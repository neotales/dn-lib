# ndocker — Neotales.Docker.Cli

`ndocker` drives the Neotales Docker libraries from a terminal. It calls the
Engine, Compose, BuildKit, OCI Distribution, Ansi and Sprig projects in this tree.
It does not invoke `docker`, `docker compose`, or `ssh`, discover CLI plugins,
or start a daemon.

```sh
ndocker --help
ndocker version
ndocker ps
ndocker compose -f compose.yaml config
ndocker build -t app:local .
```

This is a framework-dependent .NET tool, packaged as `Neotales.Docker.Cli`
with command/apphost name `ndocker`. The target framework comes from the
repository's `$(Fx)`, not a separate SDK pin. No backup build configuration is
required. The CLI-local targets import the repository's normal targets and
exclude this executable from their library-trimming default.

## Commands and scope

Use command help for the supported flags; this import does not claim full Docker
CLI parity. The imported Engine, container, image, network, volume, config,
secret, plugin, context, Swarm, Compose, registry-login and prune handlers call
the corresponding library operations. Aliases such as `container ls`, `image ls`
and `system info` share their original handlers.

`build` uses the Engine's default-driver BuildKit control/session path, not
legacy `POST /build`. Build context filtering and Dockerfile capture are supplied
by `ComposeBuildKitContext`. Target, platforms, build arguments, labels, pull,
cache imports and no-cache map to `BuildKitSolveOptions`. The compatibility
flags `--rm` and `--force-rm` have no effect with BuildKit, which does not create
legacy intermediate containers. Exporter/daemon failures remain errors.

## Host and context selection

`--host` / `-H` takes an explicit daemon URI and wins over `--context`. Otherwise
the Docker library resolves its normal context/environment/default endpoint.
Unix sockets, named pipes and TCP/TLS are supported. SSH endpoints are refused:
the current Docker library implements SSH by spawning native OpenSSH, which this
tool's no-shell-out contract does not permit. No alternative SSH protocol is
implemented in the CLI.

`--raw-error` selects raw Engine error bodies instead of formatted error messages.

## Compose and Sprig

Compose-wide options belong **before** the subcommand, for example:

```sh
ndocker compose --sprig -f compose.yaml config
ndocker compose --project-directory ./app --profile production up
```

Options include file/project selection, environment files, values files, profiles,
explicit environment pairs and safe Sprig rendering. Parsing, interpolation,
includes, merge rules, local apply and OCI publish layout belong to the Compose
library, not reimplementations in this tool. The library's git include fetch is
unchanged.

The backup's external command/URL-helper runner was removed. `$(...)` expressions
enabled by `ndocker.json` are explicitly rejected, even when `allowedCommands`
names an executable. A configured `urlCommands` scheme is rejected when used;
unmapped URLs remain unchanged. Provide resolved values via environment inputs
instead. No secret manager is opened by a helper process.

## Test lanes

From the `dn/lib` root:

```sh
mise exec -- dotnet test docker/Cli/test/Neotales.Docker.Cli.Tests.csproj -c Release
```

The unit project is included in `lib.slnx`. Command tests run in-process and
require no daemon. One bounded smoke test launches the built `ndocker --help`
apphost and asserts its command name.

`e2e/Neotales.Docker.Cli.E2E.csproj` is deliberately **not** in `lib.slnx`.
Its imported apphost/daemon lane remains a separate opt-in command guarded by
`NDOCKER_CLI_E2E_TESTS=1`; solution tests never run that lane. Building or restoring
it does not opt in or start a daemon.

The source backup is read-only. No environment files, vectors, keys, vault
contents, backup root build settings or workflows are part of this import.
