# Neotales.Extensions.Resilience.Http

HttpClient and hosting integration for the Neotales resilience pipeline: one call
registers a named client, names the pipeline that protects it, and keeps the
resilience handler outermost so a retried request passes through the caller's own
handlers on every attempt.

## What it does

- **`AddResilienceHttpClient`.** Registers a named `IHttpClientFactory` client and,
  when a pipeline name is given, adds the resilience handler to it. The name is either
  passed directly or read from `Resilience:HttpClients:<name>:Pipeline`.
- **The handler is outermost.** A retry is only correct from the outside: a handler
  placed inside another one would see that handler's own failures, and a request that
  the caller appends its own handler for has to be replayed through it on every
  attempt, not once.
- **The pipeline is resolved per request.** The registry is consulted when a request
  is made rather than when the client is built, so a configuration reload that
  replaces a pipeline reaches a client that was created before the reload, and a
  name that is not registered fails on the first request with the name in the message.
- **Nothing is replayed that cannot be.** A request with a body is sent exactly once,
  whatever its method, because a content stream may not be read twice.

## What it does not do

- It is not a policy engine. The policies, the classifier and the defaults are in
  `Neotales.Resilience.Core` and `Neotales.Resilience.Http`; this package wires them
  to `IHttpClientFactory` and nothing else.
- It does not retry a request whose body it cannot rebuild. That is what
  `Neotales.Resilience.Http.ResilienceHttpClient` is for: it takes a factory, so a
  body is built again for each attempt.
- It does not start a host. There is no `IHost` extension here; a host calls
  `AddResilienceHttpClient` on its service collection.
- A missing `Resilience:HttpClients:<name>:Pipeline` key registers a client with no
  resilience rather than failing at startup. An operator who adds the key later gets a
  client that is not retried until the host restarts, which is the trade this overload
  makes deliberately.

## Install

```bash
dotnet add package Neotales.Extensions.Resilience.Http
```

The package targets `net11.0` and depends on `Neotales.Resilience.Http`,
`Neotales.Extensions.Resilience`, `Microsoft.Extensions.Http` and
`Microsoft.Extensions.Configuration`.

## Usage

```csharp
services.AddResilience(configuration);
services.AddResilienceHttpClient("catalog", configuration);

var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("catalog");
```

Or naming the pipeline directly, which needs no configuration at all:

```csharp
services.AddResilience()
    .AddPipeline("catalog", () => new ResiliencePipeline());
services.AddResilienceHttpClient("catalog", "catalog");
```

The `IHttpClientBuilder` comes back, so the rest of the registration is the caller's:

```csharp
services.AddResilienceHttpClient("catalog", "catalog")
    .AddHttpMessageHandler(() => new CorrelationHandler())
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler());
```

## Defaults, and the tests that hold them to it

| Behaviour | Value | Asserted by |
| --- | --- | --- |
| No pipeline name | no resilience, and one attempt | `ResilienceHttpClientBuilderExtensionsTests.No_pipeline_disables_resilience` |
| A replayable safe request | retried through the named pipeline | `ResilienceHttpClientBuilderExtensionsTests.Named_pipeline_retries_replayable_safe_requests` |
| A request with a body | sent once | `ResilienceHttpClientBuilderExtensionsTests.Request_bodies_are_not_replayed_implicitly` |
| Handler order | the resilience handler stays outermost | `ResilienceHttpClientBuilderExtensionsTests.Resilience_handler_remains_outermost_when_handlers_are_appended` |
| Cancellation | reaches the inner handler | `ResilienceHttpClientBuilderExtensionsTests.Cancellation_is_propagated_to_the_inner_handler` |
| Telemetry | a request URL never becomes a tag | `ResilienceHttpClientBuilderExtensionsTests.Http_telemetry_does_not_export_request_urls` |

## Compatibility

[`../docs/compatibility.md`](../docs/compatibility.md) records the
`Microsoft.Extensions.Http` row — the handler chain this package inserts itself into —
and the request body rule.

## Release gate

[`RELEASE-GATE.md`](RELEASE-GATE.md) names the matrix a release has to be measured
on, the configuration keys and the handler position that must not change without a
major version, and what counts as evidence that a retried request really went through
the caller's handlers twice.

## Licence

MIT.
