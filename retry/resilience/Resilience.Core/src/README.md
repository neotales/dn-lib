# Neotales.Resilience.Core

Retry with backoff, timeouts, circuit breaking, bulkheads, token bucket rate
limiting, hedging and fallback, over an outcome type that reports a failure as data
rather than as an exception.

## What it does

- **An outcome, not an exception.** An operation that fails returns
  `Outcome<T>`, which says whether it succeeded, failed, was cancelled, timed out or
  was rejected, and keeps the value it produced when there was one. A caller reads
  what happened instead of wrapping the call in a try.
- **A pipeline that classifies.** `ResiliencePipeline` is the one place that
  catches. It runs the operation, decides whether what came back is a failure, and
  tells an observer. Every policy below calls into it, so all of them see the same
  classification and the same cancellation handling.
- **Retry.** `RetryExecutor` repeats a handled failure, with a caller-supplied
  delay generator and a caller-supplied wait, so a backoff can be a jittered
  exponential curve or a virtual clock in a test.
- **Timeout.** `TimeoutExecutor` bounds an operation with a derived cancellation
  token and reports `TimedOut` when the bound is exceeded.
- **Circuit breaking.** `CircuitBreaker` counts consecutive handled failures, refuses
  work while open without attempting it, and lets exactly one probe through after the
  break. Its state is readable, so a caller can report it and fall back rather than
  discover it from a rejection.
- **Concurrency and rate.** `Bulkhead` bounds how many operations run at once and
  how many wait; `TokenBucketRateLimiter` bounds how often they start, allowing a
  burst up to the bucket.
- **Hedging and fallback.** `HedgingExecutor` sends a second attempt when the first
  has not answered; `FallbackExecutor` supplies a substitute value for a handled
  failure.
- **A named registry.** `ResiliencePipelineRegistry` holds the pipelines a host
  resolved, so a reload can replace one without disturbing work in flight.

## What it does not do

- It is not a client. Nothing here knows about HTTP, a database or a queue; the
  protocol-specific classification is in `Neotales.Resilience.Http` and the
  registrations are in the two `Neotales.Extensions.Resilience` packages.
- It is not a policy engine with a configuration language. The knobs are a constructor
  argument and a `readonly record struct`, not a document somebody can edit at
  runtime.
- It does not decide what is worth retrying. That is the classifier's job, and a
  pipeline's default classifier only understands the `Neotales.Core` result type.
- The defaults are documented, and each is asserted by a test. They are not implied
  and they are not all the same: a bulkhead defaults to rejecting rather than
  queueing, and a retry defaults to no delay at all.

## Install

```bash
dotnet add package Neotales.Resilience.Core
```

The package targets `net11.0` and depends on `Neotales.Core`, which supplies the
result type it classifies.

## Usage

A policy is a shared object per dependency, not a wrapper per call site:

```csharp
using Neotales.Core;
using Neotales.Resilience;

// One breaker and one retry policy for the dependency, resolved once.
var breaker = new CircuitBreaker(
    new ResiliencePipeline(ExceptionClassifiers.Handle<TimeoutException>()),
    new CircuitBreakerOptions { FailureThreshold = 5, BreakDuration = TimeSpan.FromSeconds(30) });

var retry = new RetryExecutor(
    breaker,
    new RetryOptions
    {
        MaxAttempts = 3,
        DelayGenerator = attempt => TimeSpan.FromMilliseconds(100 * attempt),
    });

var outcome = await retry.ExecuteAsync<Order>(
    async context =>
    {
        using var activity = source.StartActivity("place-order", ActivityKind.Client);
        return await client.PlaceAsync(context.CancellationToken);
    },
    new ResilienceContext(operationKey: "place-order"));

switch (outcome.Type)
{
    case OutcomeType.Success:
        return outcome.Value!;

    case OutcomeType.Rejected:
        // The circuit was open or the attempt was not safe. Nothing was sent.
        return Order.Queued();

    default:
        return null;
}
```

The classifier is what decides the rest. A value that represents a failure is passed
to an `OutcomeClassifier<T>`, and an exception is passed to an `ExceptionClassifier`,
so a policy never has to know whether a failure arrived as an exception, as a
rejected result or as a bad status code.

## Defaults, and the tests that hold them to it

A policy that retries too hard looks exactly like one that works until an incident, so
the defaults below are the contract rather than a starting point. Each value is
asserted by a test in `DocumentedDefaultsTests`, because a change to an initialiser
moves a default without any behavioural test failing.

| Default | Value | Asserted by |
| --- | --- | --- |
| `RetryOptions.MaxAttempts` | 3, including the first | `Retry_defaults_to_three_attempts_and_no_delay` |
| `RetryOptions.DelayGenerator` | no delay at all | `Retry_defaults_to_three_attempts_and_no_delay` |
| `CircuitBreakerOptions.FailureThreshold` | 5 consecutive handled failures | `Circuit_breaker_defaults_to_five_failures_and_thirty_seconds` |
| `CircuitBreakerOptions.BreakDuration` | 30 seconds | `Circuit_breaker_defaults_to_five_failures_and_thirty_seconds` |
| `BulkheadOptions.MaxConcurrency` | 10 | `Bulkhead_defaults_to_ten_concurrent_and_no_queue` |
| `BulkheadOptions.MaxQueue` | 0, so the next caller is rejected | `Bulkhead_defaults_to_ten_concurrent_and_no_queue` |
| `TokenBucketRateLimiterOptions.Capacity` | 10, which is also the largest burst | `Rate_limiter_defaults_to_a_bucket_of_ten_refilling_at_one_per_second` |
| `TokenBucketRateLimiterOptions.TokensPerSecond` | 1 | `Rate_limiter_defaults_to_a_bucket_of_ten_refilling_at_one_per_second` |
| `HedgingOptions.Delay` | 250 ms | `Hedging_defaults_to_a_250_millisecond_delay` |
| The default exception classifier | handles every exception | `The_default_pipeline_handles_every_exception_and_observes_nothing` |

What each default *does* is covered separately, by the test that names the behaviour:
`Retry_stops_at_max_attempts` for the attempt count,
`Breaker_rejects_after_handled_result_failures_and_recovers_after_probe` for the
break, `Bulkhead_rejects_when_concurrency_and_queue_are_full` for the queue,
`Token_bucket_refills_with_injected_clock` for the refill, and
`Timeout_reports_a_synchronous_operation_that_outlives_it` for the timeout.

What is *never* retried is as much a part of the contract: a cancellation, a
rejection, a success, and an exception the classifier was told to skip.

## Compatibility

[`../docs/compatibility.md`](../docs/compatibility.md) records what is implemented
against an external specification, against which document, and what proves each row.
A row with no test behind it is `Partial`, and a test that skips for want of a daemon
is an exclusion rather than evidence.

## Release gate

[`RELEASE-GATE.md`](RELEASE-GATE.md) is a release requirement, not advice. It names
the matrix a release has to be measured on, the defaults that must not change without
a major version, and what counts as evidence that a policy still fails the way it is
documented to fail.

## Licence

MIT.
