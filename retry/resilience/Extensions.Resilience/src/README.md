# Neotales.Extensions.Resilience

Dependency injection for the Neotales resilience pipeline: one `AddResilience` call,
named pipelines registered as factories, and pipelines bound from configuration and
replaced when the configuration reloads.

## What it does

- **`AddResilience`.** Registers one `ResiliencePipelineRegistry` and one
  `ResilienceTelemetry`, both with `TryAdd`, and returns a builder for declaring
  pipelines by name.
- **Pipelines as factories.** A pipeline is registered as a factory and built when
  the registry is first resolved, so a pipeline may depend on a service the host has
  not built yet.
- **Configuration binding.** A `Resilience` section is bound to
  `ResilienceOptions`: one key per pipeline name, one option each.
- **Reload without interruption.** A configuration reload builds new pipelines and
  publishes them into the registry. A pipeline is immutable, so an execution that
  already resolved one keeps it until it finishes and the next call gets the new one.
  A reload that would produce an invalid configuration leaves the working pipelines
  in place rather than taking them out.
- **Bounded telemetry.** `resilience.pipeline.completions` on the
  `Neotales.Resilience` meter, with the first hundred distinct pipeline names under
  their own name and every name after that reported as `other`.

## What it does not do

- It does not start a host or reach for one. There is no `IHost` extension here; a
  host calls `AddResilience` on its service collection.
- It does not read a configuration file. It takes the `IConfiguration` the host
  already has.
- It does not export an operation key as a metric dimension. The key belongs to the
  caller, and a caller who puts a query string in one has published it. The operation
  is reported as `other` in its own right.
- It does not register the HttpClient integration. That is a separate package.

## Install

```bash
dotnet add package Neotales.Extensions.Resilience
```

The package targets `net11.0` and depends on `Neotales.Resilience.Core` and
`Microsoft.Extensions.Configuration.Binder`.

## Usage

In code:

```csharp
using Neotales.Resilience;

services.AddResilience().AddPipeline("orders", () => new ResiliencePipeline(
    ExceptionClassifiers.Skip<InvalidOperationException>()));
```

Or from configuration, which also wires the reload:

```json
{
  "Resilience": {
    "Pipelines": {
      "orders": { "HandleAllExceptions": false }
    }
  }
}
```

```csharp
services.AddResilience(configuration);
```

And then, anywhere in the host:

```csharp
var registry = provider.GetRequiredService<ResiliencePipelineRegistry>();
var outcome = registry.GetRequired("orders").Execute(_ => Send());
```

A name that exists in one place and not the other is a `KeyNotFoundException` at the
point of use, with the name in the message. That is deliberate: a policy that
silently is not the one configured is worse than a failure.

## Telemetry

| Instrument | Kind | Tags |
| --- | --- | --- |
| `resilience.pipeline.completions` | counter, on the `Neotales.Resilience` meter | `resilience.pipeline`, `resilience.operation`, `resilience.outcome`, `resilience.policy`, `resilience.reason`, `resilience.handled` |

One log line per execution at information level, on the `Neotales.Resilience`
category, with a structured template rather than an interpolated string.

The cardinality bound is a test, not a comment:
`Telemetry_limits_pipeline_metric_cardinality` drives a hundred and one distinct
names and asserts that the hundred-and-first is reported as `other`. And
`Telemetry_does_not_log_operation_keys` drives a URL with a query string in it and
asserts that no part of it reaches the log.

## Compatibility

[`../docs/compatibility.md`](../docs/compatibility.md) records the one contract this
package borrows from outside its own boundary and what proves it.

## Release gate

[`RELEASE-GATE.md`](RELEASE-GATE.md) names the matrix a release has to be measured
on, the configuration keys that must not change without a major version, and the
cardinality bound that must not be raised without a note.

## Licence

MIT.
