# Neotales.Sprig release gate

This document is a release requirement rather than advice. Read it before cutting
a release of this package. It names the matrix a release has to be measured on,
the claims that have to be re-checked, and what counts as evidence. A lane that
could not run is an exclusion with a reason, never a pass.

The `Neotales.Sprig` release tag is `template-v<semver>` and it publishes the
whole `template` group, so this gate is read together with the tables for
`Neotales.GoTemplate` and `Neotales.GoTemplate.Html`, which are in the group's
one compatibility table.

## Required matrix

| Suite | Linux | Windows | macOS | Gate |
| --- | --- | --- | --- | --- |
| Function contract, family and integration tests | Required | Required | Required | `dotnet test std/template/Sprig/test` |
| Upstream parity suite | Required | Required | Required | the same command; `SprigUpstreamParityTests` is the suite and it has no platform filter |
| Trim and native AOT smoke, published and run | Required | Not run | Not run | the `template` group's `aot-smoke` lane |
| Package metadata and dependency rules | Required | Required | Required | `dotnet pack -c Release`, then `pack-check --group template` |

The upstream parity suite is the evidence for the compatibility table's
`Supported` rows, so a release that ran it on one platform only has measured the
claim on one platform. The two `os*` path rows and the DSA private key row are
platform dependent by their subject matter rather than by exclusion, and each
says so in the table.

## Claims to re-check before the tag

- **The registry size.** `SprigFunctionContractTests.FullRegistryContainsSystemAndCryptoHelpers`
  asserts the exact number of registered names. Adding or removing a helper is a
  change to the published surface, so the number, the compatibility table and the
  changelog move in the same commit.
- **The cryptography dependency set.** Every cryptography operation in this
  package comes from `Neotales.Crypto` and `Neotales.Crypto.X509`. The project
  file's `RejectThirdPartyCryptoDependencies` target refuses any other package
  reference, so the release build failing on that message is the gate working.
  A release that needed a cryptography package outside this repository is a
  design change, not a release.
- **The recorded divergences.** Every divergence this implementation carries from
  the documented Sprig function list is a `Partial` or `Not supported` row in the
  compatibility table with the reason in it, and the divergences in
  `.agents/findings-sprig.md`. A release that closes one closes the row in the
  same commit; a release that finds a new one records it in both places.

## Security defaults and limits

- A registered helper is not a boundary. The engine's guarantee is that a
  template can only call a function the caller registered; registering this
  registry makes the clock, the environment, DNS, a random source and the key and
  certificate generators reachable from template data. A consumer who renders
  untrusted templates must not register this registry on that path, and the
  readme says so in the same words.
- `encryptAES` and `decryptAES` are CBC with no authentication and a 32-byte
  zero-padded or truncated password key, because that is what the upstream
  function means. They are not a confidentiality guarantee against anybody who can
  change the ciphertext.
- `htpasswd` with a third argument of `sha` emits a SHA-1 credential. It is
  there because an Apache htpasswd file calls that mode `sha` and a template
  written against Sprig has to produce it. bcrypt is the default.
- `bcrypt` and the `derivePassword` scrypt derivation are unbounded in the number
  of rounds a template may ask for, up to the cost `Neotales.Crypto` sets. The
  engine's total work limit bounds how many times a template may ask, which is
  the bound that is enforced.

## Release evidence

Record the operating system, the SDK build from `global.json`, the commands and
their passing output, and the number of registered helpers in the release
record. A release of a group whose upstream parity suite did not run on all three
runners has measured the compatibility table on one platform, and the record has
to say which.

## Regression sources

- The documented Sprig function list, which is what the compatibility table's
  baseline line names.
- The Go standard library's `text/template` and `html/template` for the grammar
  rows in the same table, measured on the Go 1.22 series.

The parity suite ports the *expected values* from the upstream test suite; it
does not copy upstream test code or fixtures, so the ported expectations carry
no upstream licence obligation. If a case is ever copied verbatim, the source and
its licence belong in this table, in the row that names the case, in the same
commit.
