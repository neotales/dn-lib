# Neotales.Versioning

Semantic Versioning 2.0.0 values and version constraints, as immutable types
with no dependencies.

## What it does

- `SemanticVersion` parses and formats a strict `major.minor.patch[-prerelease][+build]`
  string, and orders two versions with the SemVer precedence rules, which put a
  prerelease below the release it precedes.
- `VersionConstraint` parses a constraint expression and answers whether a
  version satisfies it. It understands `||` alternatives, the comparison
  operators `=`, `!=`, `>`, `>=`, `<`, `<=`, the caret and tilde ranges, `x`
  and `*` wildcards at any position, hyphen ranges (`1.2 - 2.3`), and comma or
  space separated conjunctions.
- Both types are `readonly struct` or `sealed class` values: parsing never
  mutates one, and no member allocates except when building a new value.

## What it does not do

- It does not fetch, resolve, publish or install a version. There is no registry
  client, no network access and no file format reader.
- It does not solve dependencies. A constraint answers a single question about a
  single version; choosing a version for a set of constraints is the caller's
  problem, or a package manager's.
- It does not implement npm's complete range grammar. The forms above are the
  ones this type accepts; anything else fails to parse rather than being
  approximated.

## Usage

```csharp
using Neotales.Versioning;

if (SemanticVersion.TryParse("2.1.0-rc.1", out var version))
{
    Console.WriteLine(version.Major);        // 2
    Console.WriteLine(version.Prerelease);   // rc.1
}

var constraint = VersionConstraint.Parse("^1.2.0 || >=2.0.0 <3.0.0");
constraint.IsSatisfiedBy(SemanticVersion.Parse("1.9.0")); // true
constraint.IsSatisfiedBy(SemanticVersion.Parse("3.0.0")); // false
```

`Parse` throws `FormatException` on invalid input and `TryParse` returns false,
so pick whichever suits the call site. The constructor throws
`ArgumentOutOfRangeException` for a negative component and `ArgumentException`
for a malformed prerelease or build identifier.

## Compatibility

This package is a library of values. It has no operating system specific code, no
native dependency and no I/O, so it behaves the same on every platform, and it
is marked trimmable and native AOT compatible.

Part of the `core` group, released with
[Neotales.Core](../Core/README.md),
[Neotales.Colors.Primitives](../Colors.Primitives/README.md) and
[Neotales.Ansi](../Ansi/README.md) under the `core-v` tag.
