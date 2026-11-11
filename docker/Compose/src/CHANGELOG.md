# Changelog

All notable changes to `Neotales.Docker.Compose` are recorded here, and this file
is the package's release notes, so it is the text a consumer reads on the package
page before installing anything.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- The Compose document, moved here from a private library. The public surface and
  the behaviour are unchanged by the move; see the compatibility table for what the
  surface covers and what it deliberately does not.
- `ComposeDocument.Parse` and a lossless syntax tree, so an extension field, an
  anchor and an alias survive resolution unchanged and the same bytes give the
  same document.
- `ComposeAppBuilder`, which merges files, streams and documents, reads `.env` and
  `env_file` in the order the specification names, expands `${NAME}` only from the
  values you supply, and runs command substitution only when you enable it.
- `ComposeResolver`, which interpolates, merges the override documents and follows
  the `include` graph from the local file system, reporting a missing include as a
  diagnostic that names the path.
- `ComposeProject.Resolve`, which expands every short form the specification
  defines into the Engine's own shapes and carries a diagnostic for every
  attribute this subset does not implement.
- `ComposePlanner` and `ComposePlanPolicy`, which produce an ordered, daemon-free
  set of Engine operations and refuse the ones that reach for the host unless a
  caller opts in per field.
- `ComposeMaterializer` and `ComposeMaterializationPolicy`, which resolve a config
  or a secret's material only from what the policy allows, and never expose the
  value in a diagnostic.
- `DockerComposeExecutor` and the local facade over it, plus the Swarm executor and
  the stack executor for a Compose 3 document.
- `develop.watch`: normalised rules, a validated plan, a coalescing session, a sync
  archive that carries only the changed file, and a secret-path refusal that is
  opt-in.
- A `build` block resolved into a `ComposeBuildRequest`, a deterministic context
  archive confined to an approved root, and a go-template compose file rendered
  before it is parsed.
- The OCI artifact path: `ComposeOciArtifactBuilder` computes the digests once,
  `ComposeOciArtifactRegistry` publishes and fetches through the OCI distribution
  transport, and every digest is re-verified after a round trip.
- Tests that cover the grammar, the merge order, the field bounds, the planner's
  request shaping, the policy refusals, the materialization rules, the swarm plan
  and the watch session. A daemon lane is declared by the group manifest.

### Changed

- The target framework moved to `net11.0`.
- The methods that had an overload pair differing only by a service selection are
  one method each with an optional `ComposeServiceSelection? selection`. The rules
  this repository builds with refuse an overload group in which more than one
  member carries optional parameters.
- `BuildStack` and `BuildStackExecutor` lost their `materialization` parameter; the
  policy moved to `ComposeSwarmExecutionOptions.MaterializationPolicy`, because the
  policy is a property of the execution rather than of the call that starts it.
- `ComposeBridge.Convert` is `Convert(ComposeDocument)` and
  `Convert(IReadOnlyList<ComposeDocument>, ComposeResolveOptions?)`; the short form
  no longer defaults its options, which is what the same rule requires.
- `ComposeOciArtifactRegistry.PullAsync` takes `progress` explicitly on the
  repository overload. The reference overload keeps its optional arguments, because
  the rule says the overload carrying optionals has to have the most parameters.
- `DockerComposeBuilder.CreateRequest` is `static`. It never read instance state.
- Names that named a kind rather than a thing were renamed: `ContainerLogStream`
  is `ContainerLogSource` and `DockerAttachedStream` is `DockerAttachment`.
- Single statement control bodies were given braces, private static members were
  moved above the instance members that follow them, and the folders were flattened
  so a namespace and its folder agree. None of that is observable from outside the
  assembly.

### Fixed

- Nothing yet. A behavioural difference from the original found during the move is
  recorded as a finding rather than changed here, so the first release is the
  original's behaviour and nothing else. The one that is a behaviour change rather
  than a defect is the materialization policy: a config or a secret that used to
  resolve from the process environment now has to be allowed by the caller, which
  is item 4 of `.agents/findings-docker-rest.md`.
