# Neotales.KeePass.Otp

HOTP (RFC 4226) and TOTP (RFC 6238): generate and verify one-time passwords, and
read and write the `otpauth://` URI that carries an enrolment. It works on the
secret alone, so it is usable on its own as well as through the KeePass adapter
in [`Neotales.KeePass.Otp.KeePass`](https://www.nuget.org/packages/Neotales.KeePass.Otp.KeePass).

## Install

```sh
dotnet add package Neotales.KeePass.Otp
```

## Generating and verifying a code

```csharp
using Neotales.KeePass.Otp;

using var secret = OtpSecret.FromBase32("MZXW6YTBOI======");
using var parameters = new TotpParameters(secret, period: 30);

var code = Totp.Generate(parameters, DateTimeOffset.UtcNow);

if (Totp.Verify(code, parameters, DateTimeOffset.UtcNow, futureWindows: 1))
{
    // The code matches this window or the next one.
}
```

`futureWindows: 1` matters. The counter is `unixSeconds / period`, so an
authenticator whose clock is thirty seconds behind produces the *next* window's
code, and a verifier that accepts only the current window rejects it. How much
drift a deployment tolerates is a decision about its users, so the window
tolerances are parameters rather than a default this package picks for you.

`Verify` also reports which window matched:

```csharp
if (Totp.Verify(code, parameters, now, pastWindows: 1, futureWindows: 1, out var window))
{
    // Record `window` so the same code is not accepted twice.
}
```

The comparison is over the whole code without an early exit. A length mismatch
returns `false` immediately, so a code's length is not treated as secret; the
digits are compared in full.

## HOTP

```csharp
using var parameters = new HotpParameters(secret, counter: 42);

var code = Hotp.Generate(parameters);
var matched = Hotp.Verify(code, parameters, lookAhead: 5, out var counter);
```

## The `otpauth://` URI

```csharp
using var otp = OtpUri.Parse("otpauth://totp/Example:alice@example.test?secret=MZXW6YTBOI======");
var code = Totp.Generate(otp.Parameters, DateTimeOffset.UtcNow);

var text = otp.ToString();
```

The reader is strict, on purpose. It refuses an unknown query parameter, a
repeated one, a label carrying two issuer separators, an issuer that disagrees
between the label and the query, a userinfo, a port, a fragment, and invalid
percent encoding. An authenticator that accepted an enrolment a stricter
implementation would reject would show the user a code that never works, with
nothing to say why.

`TryParse` is the non-throwing form. It reports `false` for a null, empty or
malformed value, and hands back nothing the caller then has to dispose.

## The secret

`OtpSecret` holds the shared secret in a `Secret<byte>` from
[`Neotales.Secrets`](https://www.nuget.org/packages/Neotales.Secrets) and clears
it on disposal, and the parameters object owns the secret, so disposing the
parameters disposes it.

`ToBase32` produces a `string`. That string is the secret, and it is a string
until the collector takes it. An `otpauth://` URI is the same: it carries the
secret verbatim, so it is a secret to store and transmit like any other, and it is
not a URL to put in a browser.

## What it does not do

- No OATH `hotp` and `totp` authentication modes. Those are a protocol above this
  one.
- No QR code encoding, so a caller renders the URI itself.
- No algorithm other than SHA-1, SHA-256 and SHA-512, and no digit count other
  than six and eight.

## Support policy

Security issues are handled as they are for the rest of this repository: report
them privately rather than in a public issue. A code that disagrees with the
RFC 4226 or RFC 6238 vectors, or with another implementation, is treated as a
defect in this package.

The claim this package makes about the specifications, with the test behind each
row, is in [`docs/compatibility.md`](../docs/compatibility.md).

## Licence

MIT. See [`LICENSE.md`](../../../LICENSE.md).
