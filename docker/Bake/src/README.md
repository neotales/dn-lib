# Neotales.Docker.Bake

Docker Bake document parsing and target resolution for .NET: groups, targets, and
`inherits` applied, as an immutable plan.

It reads the bake file and stops there. Nothing in it builds an image, calls a
daemon, or talks to BuildKit, so it composes with whichever builder you already
have instead of choosing one for you.

## Install

```bash
dotnet add package Neotales.Docker.Bake
```

## Use

```csharp
using Neotales.Docker.Bake;

var plan = BakePlanParser.Parse(await File.ReadAllTextAsync("docker-bake.json"));

foreach (var group in plan.Groups)
{
    Console.WriteLine($"{group.Name}: {string.Join(", ", group.Targets)}");
}

foreach (var target in plan.Targets)
{
    // Context, Dockerfile, tags, args, platforms, stage, no-cache and pull are
    // already resolved: `inherits` has been applied.
    Console.WriteLine($"{target.Name} -> {target.Context} {target.Dockerfile}");
}
```

`inherits` is resolved the way a bake file means it. A parent supplies the fields
the child does not set, a child replaces a key it does set, and a JSON null
*removes* a key rather than overriding it with an empty value:

```json
{
  "target": {
    "base": {
      "context": ".",
      "args": { "KEEP": "yes", "DROP": "later" }
    },
    "app": {
      "inherits": ["base"],
      "args": { "DROP": null }
    }
  }
}
```

`app.Args` is `{ "KEEP": "yes" }`. A later parent in the list wins over an earlier
one, and an unknown or circular inherit is an error rather than a partial result.

## What this package is not

- not a builder. Nothing here calls BuildKit, a daemon or the Buildx CLI, so a
  target is a resolved description and not an image
- not an HCL reader. A bake file that starts with an HCL `group` block is refused
  by name, so a caller gets "not supported" rather than a parse of the first
  object it happened to find
- not a Compose document and not a Dockerfile parser. It reads the bake file's own
  grammar; the fields a bake target can carry that this type does not model are
  ignored, not rejected
- not a Dockerfile builder front end. `ComposeBuildSupport.ExplainGap` names the
  Buildx features an Engine `POST /build` path does not reach, which is the honest
  answer for a caller who wants to know the boundary before starting

## Compatibility

The [compatibility table](../../docs/compatibility.md) is measured against a dated
bake specification baseline, and every `Supported` row names the test that proves
it.

## Licence

MIT. See [LICENSE.md](../../../../LICENSE.md).
