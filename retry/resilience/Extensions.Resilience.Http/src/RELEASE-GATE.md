# Neotales.Extensions.Resilience.Http Release Gate

This document is a release requirement rather than advice. Read it before cutting a
release: it names the matrix a release has to be measured on, the configuration keys
and the handler position that must not move without a major version, and what counts
as evidence that a retried request really went through the caller's handlers twice. A
lane that could not run is an exclusion with a reason, never a pass.

## Required matrix

| Suite | Linux | Windows | macOS | Gate |
| --- | --- | --- | --- | --- |
| Registration, handler position, body handling, cancellation, telemetry | Required | Required | Required | `dotnet test retry/resilience/Extensions.Resilience.Http/test` |

The suite is hermetic. It builds a real service provider and resolves a real
`IHttpClientFactory`, because the subject is the registration, and there is no lane
that can be excluded and no exclusion to record.

## The handler position, which is the package

The resilience handler is added first, so it is outermost. Two things depend on that
and both are asserted:

- a handler the caller appends with `AddHttpMessageHandler` runs **once per attempt**,
  not once per request. A retry that did not replay through the caller's handlers
  would drop their logging, their tracing and their correlation on every attempt but
  the first.
- a failure inside a handler the caller appended is visible to the retry.

Moving the handler inward is a breaking change. It is the one change in this package
that would turn a correct registration into a silently wrong one, so it is called out
here rather than left to a reviewer's judgement.

## Configuration keys that are the contract

| Key | Meaning | Change is |
| --- | --- | --- |
| `Resilience:HttpClients:<name>:Pipeline` | the pipeline that protects the client called `<name>` | breaking |
| no key | a client with no resilience | breaking |

A key that is present but names a pipeline that is not registered fails on the first
request with the name in the message. A key that is *absent* registers a client with
no resilience, and that is a deliberate trade rather than an oversight: an operator who
adds the key later gets a client that is not retried until the host restarts, which
is better than a host that will not start because of a missing optional key.

## What is never replayed

A request with a body is sent once, whatever the method and whatever the pipeline
says. A `HttpContent` may not be read twice, and a clone of the message would carry a
content stream that is already at the end, so a replay would send an empty body and
report success. A caller who can rebuild the body uses
`Neotales.Resilience.Http.ResilienceHttpClient`, which takes a factory; that is the
whole difference between the two packages and it is a real one.

## Release evidence

Record the operating system, the .NET version, the commands, and the passing output
in the release record. A release that cuts this package cuts all four in the group,
because a consumer who installs the HttpClient registration expects the policy and
the registration to match the version it declares.
