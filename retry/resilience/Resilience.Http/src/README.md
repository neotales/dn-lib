# Neotales.Resilience.Http

The HttpClient integration for the Neotales resilience pipeline: an outcome
classifier that reads an HTTP response, a `Retry-After` bounded by a maximum, and a
client that retries a request through a named policy and refuses to retry one that is
not safe to repeat.

## What it does

- **A response classifier.** `HttpOutcomeClassifier` decides whether a response is a
  transient failure. The default set is `408`, `429` and every status of `500` or
  above, and a caller can replace it with their own predicate.
- **A bounded `Retry-After`.** `GetRetryAfter` reads the header, caps it at a
  configured maximum so a server cannot hold a connection for an hour by asking
  nicely, and returns `null` when the header is absent.
- **A client that decides before it sends.** `ResilienceHttpClient` takes a request
  *factory* rather than a request, because a request message cannot be sent twice.
  Whether a request may be retried is decided from the method and the headers before
  anything is sent, never from the outcome of the first attempt.
- **Per-request policies.** An optional selector picks the retry executor per
  request, for a caller with one cheap endpoint and one expensive one.
- **Bounded retries.** The response of a failed attempt is disposed before the next
  one, so a retry loop does not leak a response per attempt. The response that is
  returned is the caller's to dispose.

## What it does not do

- It is not a replacement for `IHttpClientFactory`, and it is not a delegating
  handler on its own. The registration is in `Neotales.Extensions.Resilience.Http`.
- It does not retry a request it cannot rebuild. A request message is consumed by
  the first attempt, which is why the entry point is a factory.
- It does not treat an `Idempotency-Key` as a guarantee. It treats the header's
  presence as the caller saying their server honours it, which is the only part of
  the header draft a client can act on.
- It does not apply `Retry-After` on its own. The classifier reads the header and the
  policy owns the delay; connecting the two is four lines in the caller's
  `DelayGenerator`, and is left to the caller.

## Install

```bash
dotnet add package Neotales.Resilience.Http
```

The package targets `net11.0` and depends on `Neotales.Resilience.Core`.

## Usage

```csharp
using System.Net;
using Neotales.Resilience;
using Neotales.Resilience.Http;

var client = new ResilienceHttpClient(
    invoker,
    new RetryExecutor(
        new ResiliencePipeline(),
        new RetryOptions
        {
            MaxAttempts = 3,
            DelayGenerator = attempt => TimeSpan.FromMilliseconds(200 * attempt),
        }));

using var response = await client.SendAsync(
    () => new HttpRequestMessage(HttpMethod.Get, "https://api.example.test/orders/42"),
    cancellationToken: cancellationToken);
```

A `POST` is sent once, whatever the policy says. A `POST` with an `Idempotency-Key`
is retried, and a `POST` the caller knows is safe to repeat is retried when the caller
passes `allowUnsafeRetries: true`.

To honour the server's advice, plug the header into the policy:

```csharp
var classifier = new HttpOutcomeClassifier();
var retry = new RetryExecutor(
    pipeline,
    new RetryOptions
    {
        MaxAttempts = 3,
        DelayGenerator = attempt => classifier.GetRetryAfter(response, DateTimeOffset.UtcNow)
            ?? TimeSpan.FromMilliseconds(200 * attempt),
    });
```

## Defaults, and the tests that hold them to it

| Default | Value | Asserted by |
| --- | --- | --- |
| The transient status set | `408`, `429`, `500` and above | `HttpOutcomeClassifierTests.Classify_handles_default_transient_responses`, `...Classify_does_not_handle_ordinary_client_errors` |
| The idempotent method set | `GET`, `HEAD`, `PUT`, `DELETE`, `OPTIONS`, `TRACE` | `ResilienceHttpClientTests.Is_idempotent_covers_the_six_methods_rfc_9110_defines` |
| `HttpOutcomeClassifierOptions.MaxRetryAfter` | one minute | `HttpOutcomeClassifierTests.Retry_after_is_capped` |
| A retried request must be a new message | a factory, always | `ResilienceHttpClientTests.Safe_request_retries_with_fresh_messages` |
| A request that is not safe to repeat | sent once | `ResilienceHttpClientTests.Unsafe_request_is_not_retried_without_opt_in` |

## Compatibility

[`../docs/compatibility.md`](../docs/compatibility.md) records the RFC 9110 rows — the
idempotent method set, the status classes and `Retry-After` — and what proves each
one. A row with no test behind it is `Partial`, and the two `Retry-After` shapes with
no test are recorded there rather than claimed.

## Release gate

[`RELEASE-GATE.md`](RELEASE-GATE.md) names the matrix a release has to be measured
on, the status set and method set that must not change without a major version, and
what counts as evidence that a retry still reaches the server.

## Licence

MIT.
