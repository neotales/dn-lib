# Neotales.Secrets

Secret generation, secret masking, and the contracts both are reached through.
A secret is a value you should not put in a log, so the two things worth having
are a way to make one and a way to take one back out of text before that text
leaves the process.

## What it does

- **`SecretGenerator`** makes a secret from a character set, and keeps making
  candidates until a validator accepts one, so the returned value is not a
  random string that happens to satisfy a policy. `Add` builds the set,
  `SetValidator` sets the policy, and `Generate` runs the loop. The default
  validator wants at least eight characters with a lower case letter, an upper
  case letter, a digit and a symbol. `GenerateNewPassword` is the same thing
  without the state, for a caller that already has a set and a validator.
- **`SecretCharacterSets`** holds the named sets: upper case, lower case,
  digits, hyphen, underscore, brackets, spaces, and two tiers of special
  characters. `SpecialSafe` leaves out the characters that are awkward in a
  shell, a URL or a connection string; `Special` does not.
- **`SecretGeneratorExtensions`** returns the result in the shape the caller
  needs: `GenerateAsString`, `GenerateAsBytes`, `GenerateAsCharSpan`,
  `GenerateAsByteSpan` and `GenerateAsSecureString`, plus `AddDefaults` for the
  common four sets.
- **`SecretMasker`** takes secret values you tell it about and replaces each
  occurrence in arbitrary text with `*******`. Matching is case folded and
  direction insensitive, `AddDerivativeGenerator` covers a secret that is stored
  in another form such as base64, and `Mask` has a `string` and a span overload.
  `IMask` and `ISecretMasker` are the contracts; `NullSecretMasker` is the
  implementation that masks nothing, for a caller that wants the seam without
  the behaviour.
- **`Secret<T>` and `ValueSecret<T>`** hold a value in a pinned buffer that is
  encrypted under a per process key and zeroed on dispose, so a secret that sits
  in a field is not readable text in a crash dump or a swap file.
  `SecretExtensions` is the explicit way to get the plain value back out:
  `ToUnshroudedArray`, `ToUnshroudedString` and `Use` for a pinned buffer that
  is zeroed as soon as the callback returns.
- **`ISecretHasher` and `ISecretVerifier`** are the contracts for a consumer
  that stores a secret it must not be able to read back. This package declares
  them and implements neither.

## What it does not do

- It does not store a secret. There is no credential store, no keyring, no
  provider and no resolution order here. The operating system credential stores
  are [Neotales.Secrets.Keyring](../Secrets.Keyring/README.md), which this
  package does not reference.
- It does not make an insecure choice safe. A secret is as strong as its
  character set and the length it is generated at, and the default validator
  checks composition rather than entropy.
- `Secret<T>` does not defend against code in this process. The process key is
  in the process. It defends against the buffer outliving the value in readable
  form.
- It does not mask a secret it has not been told about. A masker replaces what
  it was given; it is not a detector, and a value it has never seen passes
  through unchanged.
- It does not hash. `ISecretHasher` is a contract, and there is no
  implementation to accidentally ship a weak one.

## Usage

```csharp
using Neotales.Secrets;

// A 16 character secret from the four default sets, with the default validator.
var generator = new SecretGenerator().AddDefaults();
var secret = generator.Generate(16);
```

```csharp
// A four digit pin needs a validator that does not demand a symbol.
var pin = new SecretGenerator()
    .Add(SecretCharacterSets.Digits)
    .SetValidator(static _ => true)
    .Generate(4);
```

```csharp
using Neotales.Secrets;

// Mask a known secret out of anything on its way to a log.
var masker = new SecretMasker();
masker.Add(secret);

Console.WriteLine(masker.Mask($"connecting with {secret}"));
// connecting with *******
```

```csharp
// A secret held in a field is encrypted at rest and zeroed on dispose.
using var held = new Secret<char>("token".AsSpan());
Console.WriteLine(held.Length);

// Explicit, and only where the plain value is genuinely needed.
string plain = held.ToUnshroudedString();
```

## Compatibility

Windows, Linux and macOS. `SecureString` is a platform type that does nothing
useful on any of them, so `GenerateAsSecureString` exists for the shape rather
than for the protection; a `Secret<T>` is the protected one.

Part of the `io` group, released with
[Neotales.DotEnv](../DotEnv/README.md) and
[Neotales.Secrets.Keyring](../Secrets.Keyring/README.md) under the `io-v` tag.
