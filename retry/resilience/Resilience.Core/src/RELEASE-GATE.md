# Neotales.Resilience.Core Release Gate

This document is a release requirement rather than advice. Read it before cutting a
release: it names the matrix a release has to be measured on, the defaults that must
not move without a major version, and what counts as evidence that a policy still
fails the way it is documented to fail. A lane that could not run is an exclusion with
a reason, never a pass.

## Required matrix

| Suite | Linux | Windows | macOS | Gate |
| --- | --- | --- | --- | --- |
| Policy, pipeline, registry, telemetry-free unit tests | Required | Required | Required | `dotnet test retry/resilience/Resilience.Core/test` |
| `DocumentedDefaultsTests` | Required | Required | Required | the same run; a default is a contract |
| PostgreSQL and Redis container cases | Required | Not measured in this import | Not measured in this import | a missing Docker socket fails explicitly; otherwise Testcontainers runs the fixture |
| Known-defect assertions | Required as skips, with the reason present | Required as skips | Required as skips | a defect whose reason was deleted is a defect nobody finds again |

## Defaults that are the contract

These are the numbers a consumer sizes a system around. A change to any of them is a
major version, a line in the changelog, and a deliberate decision rather than a
default that drifted while somebody edited a constructor.

| Default | Value |
| --- | --- |
| Retry attempts, including the first | 3 |
| Retry delay | none |
| Circuit breaker failure threshold | 5 consecutive handled failures |
| Circuit breaker break duration | 30 seconds |
| Bulkhead concurrency | 10 |
| Bulkhead queue | 0, so the next caller is rejected |
| Rate limiter bucket | 10, which is also the largest burst |
| Rate limiter refill | 1 token per second |
| Hedging delay | 250 ms |
| Exception handling | every exception is a handled failure |

What is *never* retried is as much a part of the contract as what is: a cancellation,
a rejection, a success, and an exception the classifier was told to skip.

## What a timeout does and does not do

A timeout is a cancellation token, not a thread. A synchronous operation that does
not observe the token runs to completion, and the executor then reports `TimedOut` and
discards the value. `Timeout_reports_a_synchronous_operation_that_outlives_it` pins
that, and it is the reason this gate exists as well as documentation: a caller who
puts a timeout in front of a blocking call has not bounded the work, only stopped
trusting the answer.

## Release evidence

Record the operating system, the .NET version, the commands, and the passing output
in the release record. A skipped container test is an environmental exclusion, not
evidence that the bulkhead or the rate limiter is correct. A skipped known-defect
assertion is a record of a defect that is still open, and it is not evidence of
anything either.

## Open defects at the time of writing

Three, all recorded in `.agents/findings-retry.md` with an assertion in the tree that
skips and names each one:

1. `RetryExecutor` does not null check the pipeline its two-argument constructor
   takes, so a missing dependency surfaces as a `NullReferenceException` on first use.
2. `HedgingOptions.Delay` is not validated, so a negative delay escapes
   `HedgingExecutor.ExecuteAsync` as an `ArgumentOutOfRangeException` from
   `Task.Delay` rather than becoming an outcome.
3. The synchronous and asynchronous retry entry points disagree about whether a
   non-positive delay reaches `DelayAsync`.

None of them is fixed by this migration, because a migration carries behaviour rather
than changing it. A release cut with them open is a release with three known defects
and this document is where it says so.
