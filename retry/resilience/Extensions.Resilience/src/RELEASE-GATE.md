# Neotales.Extensions.Resilience Release Gate

This document is a release requirement rather than advice. Read it before cutting a
release: it names the matrix a release has to be measured on, the configuration keys
and the bound that must not move without a major version, and what counts as evidence
that a reload did not disturb work in flight. A lane that could not run is an
exclusion with a reason, never a pass.

## Required matrix

| Suite | Linux | Windows | macOS | Gate |
| --- | --- | --- | --- | --- |
| Registration, configuration binding, reload, telemetry | Required | Required | Required | `dotnet test retry/resilience/Extensions.Resilience/test` |

The suite is hermetic. There is no daemon, no network and no fixture process, so
there is no lane that can be excluded and no exclusion to record.

## Configuration keys that are the contract

A key is an interface. Renaming one is a breaking change for every host that uses it,
and a consumer's configuration file is not recompiled when this package changes.

| Key | Meaning | Change is |
| --- | --- | --- |
| `Resilience` | the section this package binds | breaking |
| `Resilience:Pipelines:<name>` | declares the pipeline called `<name>` | breaking |
| `Resilience:Pipelines:<name>:HandleAllExceptions` | whether every exception is a handled failure; defaults to `true` | breaking, and a default |
| `Resilience:HttpClients:<name>:Pipeline` | read by the sibling HttpClient package | breaking |

A pipeline name is compared ordinally and has to match the name in code exactly. A
name declared in one place and not the other is a `KeyNotFoundException` at the point
of use, with the name in the message, rather than a silent fallback to a default.

## The bound that must not be raised quietly

`resilience.pipeline.completions` reports the first hundred distinct pipeline names
under their own name and every name after that as `other`. Raising the bound is a
change to what a metrics backend is asked to hold, so it is a major version and a
note here, not a constant edit.

The bound is a test, not a comment: `Telemetry_limits_pipeline_metric_cardinality`
drives a hundred and one names and asserts that the hundred-and-first arrives as
`other`.

## What is never exported

An operation key is the caller's, and the pipeline name is bounded; neither an
operation key nor a request URL is ever promoted to a metric dimension. Two tests
hold that: `Telemetry_does_not_log_operation_keys` and, in the sibling HttpClient
package, `Http_telemetry_does_not_export_request_urls`. A release that changes either
has published a caller's data, and this document is where it says so.

## Release evidence

Record the operating system, the .NET version, the commands, and the passing output
in the release record. A release that cuts this package cuts all four in the group,
because a consumer who installs the HttpClient registration expects the policy to
match the version it declares.
