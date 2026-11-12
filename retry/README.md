# retry

Retry, backoff, circuit breaking and the integrations that make them easy to
apply to an `HttpClient` or a host.

## What belongs here

Resilience policy and the execution pipeline around it: what to retry, how long
to wait, when to stop, and what counts as a failure at all. The dependency
injection and hosting registrations belong here too, because a consumer should
not have to wire a policy by hand to get the documented behaviour.

## What does not belong here

Retries written for one specific client, a queue implementation, or a circuit
breaker for a dependency that is not ours. This area is the general mechanism;
an area that needs a domain specific policy composes it.

## Groups

| Group | Packages | Tag |
| --- | --- | --- |
| `retry` | `Neotales.Resilience.Core`, `Neotales.Resilience.Http`, `Neotales.Extensions.Resilience`, `Neotales.Extensions.Resilience.Http` | `retry-v` |

One group, because a consumer who installs the HttpClient integration expects
the core policy to match the version it declares, and a split would make that a
guess.

## The documented defaults are the contract

This area is the easiest to get wrong quietly, because a policy that retries too
much looks exactly like one that works until an incident. So:

- every default is documented, not just the ones that are convenient;
- every documented default has a test that asserts it;
- what is never retried is documented as explicitly as what is;
- a test application in the tree exercises a real bounded call sequence in CI,
  and is never packed.

## Compatibility table

The group mirrors the resilience primitives it wraps, so it keeps a table at
`retry/resilience/docs/compatibility.md` recording the version of those
primitives a consumer ends up with. The `std` boundary is the reason this area
can be understood on its own.
