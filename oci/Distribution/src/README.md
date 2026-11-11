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
- not a referrers client. The image index builder composes an index from
  descriptors the caller already has; nothing here reads or writes the referrers
  API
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
