# Neotales resilience compatibility

Four packages, one surface: the policies, the HTTP classification, and the two
registrations that wire them into a container. This table is the claim a consumer
cannot check for themselves — what is implemented, against which document, and what
proves it. Anything not listed here is not supported.

## Baseline

The external surface is HTTP, and the baseline is the document the HTTP parts are
read against. The policy mechanics are this repository's own and have no external
reference: the one thing they borrow is the result contract from the `std` core
group, which is named below so the boundary is visible rather than implied.

| What | Value |
| --- | --- |
| Measured against | RFC 9110, *HTTP Semantics*, June 2022, for the status classes, the idempotent method set and `Retry-After` |
| Client registration measured against | `Microsoft.Extensions.Http` 10.0.12, the `IHttpClientFactory` handler chain |
| Result contract measured against | `Neotales.Core`, the `IResult` surface, which is this repository's own and not an external specification |
| Re-measured on | 2026-11-12, on `net11.0`, linux-x64 |
| Other platforms | Not re-measured during this import |

**The Idempotency-Key row names a draft whose revision this table does not pin.**
The header is standardised in an IETF internet-draft, not in an RFC, and the
revision a consumer's server implements is not recorded here. That is a gap in the
measurement rather than a claim about the surface, and it is the reason that row is
`Partial` rather than `Supported`.

## The table

| Feature | Reference | Status | Notes | Evidence |
| --- | --- | --- | --- | --- |
| Idempotent methods retried with no opt-in | RFC 9110 §9.2.2 | Supported | `GET`, `HEAD`, `PUT`, `DELETE`, `OPTIONS` and `TRACE`. A `GET` is retried and a `POST` is sent once, with no configuration on either. | `Neotales.Resilience.Http.Tests.ResilienceHttpClientTests.Safe_request_retries_with_fresh_messages`, `Neotales.Resilience.Http.Tests.ResilienceHttpClientTests.Unsafe_request_is_not_retried_without_opt_in` |
| Idempotent method set, one test per method | RFC 9110 §9.2.2 | Supported | Each of the six methods is asserted individually rather than through the two cases above, so a change to the set is a failing test rather than a behaviour nobody notices. | `Neotales.Resilience.Http.Tests.ResilienceHttpClientTests.Is_idempotent_covers_the_six_methods_rfc_9110_defines` |
| `Idempotency-Key` as the opt-in for a non-idempotent method | the IETF `Idempotency-Key` header draft, revision not pinned | Partial | The client honours the header name as the signal to retry a `POST`, which is the part of the draft that concerns a client. The rest of the draft is a server's contract and none of it is implemented here, and the draft revision this was read against is not recorded above. | `Neotales.Resilience.Http.Tests.ResilienceHttpClientTests.Idempotency_key_allows_unsafe_request_retry` |
| Default transient status set | RFC 9110 §15 | Supported | `408`, `429` and every status of `500` or above are handled; `400` is returned to the caller. The set is `HttpOutcomeClassifierOptions.IsTransient` and a caller can replace it. | `Neotales.Resilience.Http.Tests.HttpOutcomeClassifierTests.Classify_handles_default_transient_responses`, `Neotales.Resilience.Http.Tests.HttpOutcomeClassifierTests.Classify_does_not_handle_ordinary_client_errors` |
| `Retry-After`, delay-seconds form | RFC 9110 §10.2.3 | Supported | Read from the response and capped at `MaxRetryAfter`, one minute by default, so a server cannot hold a connection for an hour by asking nicely. | `Neotales.Resilience.Http.Tests.HttpOutcomeClassifierTests.Retry_after_is_capped` |
| `Retry-After`, HTTP-date form | RFC 9110 §10.2.3 | Partial | The date is converted against a clock the caller supplies, and a date in the past becomes `TimeSpan.Zero`. No test drives either shape, so both are read but not proven. | |
| `Retry-After` absent from the response | RFC 9110 §10.2.3 | Partial | Returns `null`, which is what a delay generator consumes. No test drives the absent case, so it is read but not proven. | |
| A request body is never replayed | RFC 9110 §9.3 | Supported | The registered handler sends a request with content exactly once, whatever the method and whatever the pipeline says. | `Neotales.Extensions.Resilience.Http.Tests.ResilienceHttpClientBuilderExtensionsTests.Request_bodies_are_not_replayed_implicitly` |
| The resilience handler is the outermost in the chain | `Microsoft.Extensions.Http` 10.0.12 | Supported | A handler the caller appends runs once per attempt, not once per request, which is the only position a retry is correct from. | `Neotales.Extensions.Resilience.Http.Tests.ResilienceHttpClientBuilderExtensionsTests.Resilience_handler_remains_outermost_when_handlers_are_appended` |
| A rejected result is a handled failure | `Neotales.Core`, the `IResult` surface | Supported | A rejected `Result` is classified as a failure and retried; a result holding a value is a success. This is the `std` boundary of the group and the one contract it borrows. | `Neotales.Resilience.Core.Tests.ResiliencePipelineTests.Execute_classifies_failed_result_without_throwing`, `Neotales.Resilience.Core.Tests.ResiliencePipelineTests.Execute_classifies_successful_value_result_as_success` |
| `Retry-After` is applied without being asked for | RFC 9110 §10.2.3 | Not supported | The classifier reads the header and the policy owns the delay, and nothing connects them. A caller that wants the server's advice honoured plugs `GetRetryAfter` into its own `RetryOptions.DelayGenerator`; the wiring is four lines and is left to the caller. | |
| Network fault injection: latency, bandwidth, connection reset | Toxiproxy 2.12.0 | Supported | The fixture probes the HTTP control endpoint with a bounded wait, without requiring a shell in the image. | `Neotales.Resilience.Http.Tests.ToxiproxyContainerTests` |
| A deadline enforced by a thread | — | Not supported | A timeout here is a cancellation token, so a synchronous operation that does not observe the token runs to completion and its value is discarded. There is no way to abandon work that does not cooperate. | |

## What the evidence is, and where it is not

Every Evidence cell names tests in one of the four test projects in this group.
The two registration test projects are hermetic. Core and HTTP also contain
container tests, which require the Docker driver.

The **PostgreSQL** and **Redis** cases in `Neotales.Resilience.Core.Tests` start a real
container. If `/var/run/docker.sock` is absent, the tests fail with an explicit
message that the docker driver was not available. Otherwise Testcontainers starts
the fixture and reports any driver failure. They
exercise the container library rather than this one, apart from the one case that puts
a bulkhead in front of a real `pg_isready`, and that case is what the fixture exists
for. They are kept rather than deleted, because a deleted test is a defect nobody
finds again.

The **Toxiproxy** cases in `Neotales.Resilience.Http.Tests` use the same explicit
socket requirement and run without an opt-in environment variable. Readiness polls
the control endpoint for at most 30 seconds, so the shell-less image needs no
in-container shell probe.

## What a `Partial` row is waiting for

Two rows, and both are small. The `Retry-After` date form and the absent case are two
assertions in a test class that already exists, written against a header shape .NET
already models; they are not written because a migration should not author the
coverage a table is measured against. The `Idempotency-Key` revision is a line of
text. None of the three is a design question, and all three are recorded in
`.agents/findings-retry.md` rather than in a comment here, because a finding belongs
where the next person will look for it.
