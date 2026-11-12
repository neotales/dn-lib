# Neotales.Oci.Distribution

An OCI Distribution Specification client for .NET: content addressing, blob and
manifest transfer, the registry bearer token challenge, and deterministic image
index composition.

It is deliberately small. It speaks the registry API over `HttpClient` and nothing
else, so it composes with an engine client, a Compose document model or a build
pipeline rather than replacing any of them.

## Install

```bash
dotnet add package Neotales.Oci.Distribution
```

## Use

```csharp
using Neotales.Oci.Distribution;

await using var registry = new OciDistributionClient(new Uri("https://registry.example"));

// Upload a blob. The digest is computed unless the caller already has it.
var digest = await registry.UploadBlobAsync("team/app", bytes);

// Publish a manifest over the blob.
var manifest = BuildManifest(digest, bytes.Length);
await registry.PutManifestAsync(
    "team/app",
    "stable",
    manifest,
    "application/vnd.oci.image.manifest.v1+json");

// Read it back. The returned digest is computed from the bytes, not copied from
// a header the registry sent.
var (content, mediaType, verified) = await registry.GetManifestAsync("team/app", "stable");
```

Compose an image index. The same descriptors in any order produce byte-identical
output, which is what makes the index's digest a stable reference:

```csharp
var index = OciImageIndexBuilder.Create(
[
    new OciManifestDescriptor(
        OciImageIndexBuilder.ImageManifestMediaType,
        amd64Digest,
        amd64Size,
        new OciPlatform("linux", "amd64")),
    new OciManifestDescriptor(
        OciImageIndexBuilder.ImageManifestMediaType,
        arm64Digest,
        arm64Size,
        new OciPlatform("linux", "arm64", "v8")),
]);

await registry.PutManifestAsync(
    "team/app",
    index.Digest,
    index.Manifest,
    OciImageIndexBuilder.MediaType);
```

## Inspect image attestations

```csharp
var statements = await registry.GetImageAttestationsAsync(
    "team/app", "stable", cancellationToken);
foreach (var statement in statements)
    Console.WriteLine($"{statement.SubjectDigest}: {statement.PredicateType}");
```

An OCI/Docker image index is traversed using BuildKit's
`vnd.docker.reference.type=attestation-manifest` and
`vnd.docker.reference.digest` annotations. Both legacy image-style attestation
manifests and OCI artifacts with `application/vnd.docker.attestation.manifest.v1+json`
and a `subject` are accepted. For a direct runnable image-manifest reference,
the client queries OCI referrers filtered by that artifact type. Referrer pages
may stay within the same registry repository only. An HTTP 404 on the referrers
API falls back to the OCI-defined `sha256-<digest>` tag. If that is unavailable
too, the error is propagated rather than mistaken for an empty list. A valid index without attestations
or an empty referrers result returns an empty list.

The reader fetches `application/vnd.in-toto+json` blobs, not image layers or
image configs. It returns the image/attestation/blob digests, predicate type,
and a lossless, independently retained `JsonElement` statement. Unknown layer
media types are ignored. SHA-256 digests (including requested manifest digests
without a registry digest header), descriptor sizes, subject associations, and
predicate annotations are checked. This does **not** verify signatures or make
provenance/SBOM claims trustworthy.

Inspection is bounded: 8 MiB per manifest/page, 80 MiB per statement, 256
descriptors per index/page, 256 statements, 32 referrer pages/32 MiB of referrer
metadata, and 128 MiB total. `MaxResponseBytes` can further reduce each response
limit. Cancellation propagates through all reads. These inspection limits do
not change the existing blob/manifest transfer defaults.

Format references: [BuildKit attestation storage](https://github.com/moby/buildkit/blob/master/docs/attestations/attestation-storage.md)
and [OCI referrers API](https://github.com/opencontainers/distribution-spec/blob/v1.1.0/spec.md#listing-referrers).

## Credentials

`OciDistributionClient` never stores a credential. Supply an
`IOciRegistryCredentialProvider` and it is consulted before each request, with the
absolute URI about to be sent, so a provider can return a credential scoped to a
host, a repository or a challenge realm rather than one global secret.

```csharp
sealed class TokenProvider : IOciRegistryCredentialProvider
{
    public ValueTask<OciRegistryCredential?> GetCredentialAsync(
        Uri requestUri,
        CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult<OciRegistryCredential?>(
            OciRegistryCredential.Bearer(await AcquireAsync(requestUri, cancellationToken)));
    }
}
```

A registry that answers `401` with a `Bearer` challenge is handled without any
provider involvement: the client reads `realm`, `service` and `scope` from the
challenge, asks the realm for a token, and replays the request once.

## What the client verifies

Everything the registry returns is checked rather than trusted, because a registry
that answers with the wrong bytes is indistinguishable from a correct one until
something further along fails:

- a blob is hashed before it is returned, and a mismatch is an error
- a manifest is checked against `Docker-Content-Digest` when the registry sends one
- an upload location must be on the same origin as the registry, and a location
  that is not is rejected before the blob, or the credential, is sent
- a repository name must be in the canonical lowercase form, so a traversal
  segment cannot address a different repository
- a blob upload is refused locally when a caller supplied a digest that does not
  match the content, so a mismatch costs no bandwidth

## What this package is not

- not a Docker Engine client, a Compose document, a BuildKit session or a Bake
  file
- not a registry administration surface: no catalog, no tag listing, no delete, no
  garbage collection
- not a general artifact publisher or signature verifier. Attestation inspection
  uses referrers for a direct image manifest; it does not publish signatures
- not a `HttpClient` factory. It builds and owns its own, or sends through a
  `HttpMessageHandler` the caller supplies

The [compatibility table](../../docs/compatibility.md) is measured against a dated
specification baseline, and every `Supported` row names the test that proves it.

## Compatibility

The API shape follows the OCI Distribution Specification v1.1 and the token
authentication specification. A registry that implements those answers every
`Supported` row in the table.

## Licence

MIT. See [LICENSE.md](../../../../LICENSE.md).
