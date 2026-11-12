# Neotales.Resilience.Http Release Gate

This document is a release requirement rather than advice. Read it before cutting a
release: it names the matrix a release has to be measured on, the sets that must not
move without a major version, and what counts as evidence that a retry still reaches
the server. A lane that could not run is an exclusion with a reason, never a pass.

## Required matrix

| Suite | Linux | Windows | macOS | Gate |
| --- | --- | --- | --- | --- |
| Classifier, idempotent method set, retry selection, request rebuilding | Required | Required | Required | `dotnet test retry/resilience/Resilience.Http/test` |
| Scenario application cases | Required | Required | Required | hosted in process by `Microsoft.AspNetCore.Mvc.Testing` |
| Network fault injection through Toxiproxy | Required | Not measured in this import | Not measured in this import | requires the Docker driver; see below |

## Sets that are the contract

| Set | Value | Source |
| --- | --- | --- |
| Idempotent methods | `GET`, `HEAD`, `PUT`, `DELETE`, `OPTIONS`, `TRACE` | RFC 9110 §9.2.2 |
| Transient statuses | `408`, `429`, `500` and above | the default predicate |
| Longest honoured `Retry-After` | 1 minute | `MaxRetryAfter` |
| An unsafe request | sent once, whatever the policy says | the eligibility check |

The first three are external: the method set and the status classes are RFC 9110, and
the compatibility table records them with the test that proves each one. The fourth
is a choice, and it is the choice that makes this package safe to use against an
endpoint nobody here wrote.

## Release evidence

Record the operating system, the .NET version, the commands, and the passing output
in the release record. The scenario application cases are the ones that matter for
this package: a stub handler returns whatever the test tells it to return, so a retry
loop that never retried and one that retried eleven times both pass against a stub.
The scenario application counts the requests that arrived and hashes the body that
came with them, which is what makes the difference visible. A release may not claim
its retry behaviour is correct on the strength of the handler-based cases alone.

## The fault injection lane

`ToxiproxyContainerTests` runs whenever the tests run. A missing
`/var/run/docker.sock` fails explicitly with a message that the docker driver was
not available. Otherwise Testcontainers starts the fixture. Readiness polls the
HTTP control endpoint with a 30-second timeout, avoiding the shell probe that
could not run in this image. No opt-in environment variable is required.

The consequence for a release is concrete. The four library-level cases in that file
— a reset being retried, a latency being timed out, a latency being observed, a
recovery after a toxic is removed — are the only tests here that measure a retry
against a real transport fault rather than a scripted status. These cases passed
on linux-x64 during the import on 2026-11-12. A release must rerun them rather than
treat that result as evidence for another platform or a later version.
