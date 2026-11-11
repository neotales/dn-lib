# Neotales.KeePass.Otp.KeePass

Reads and writes KeePassXC's protected `otp` entry field, as the
[`Neotales.KeePass.Otp`](https://www.nuget.org/packages/Neotales.KeePass.Otp)
secret. It is the adapter between a KDBX entry and the format-independent OTP
types, and it is deliberately small: a KDBX entry carries the enrolment as one
protected string, and this package turns that string into a secret and back
without the caller parsing a field.

## Install

```sh
dotnet add package Neotales.KeePass.Otp.KeePass
```

## Reading an enrolment

```csharp
using Neotales.KeePass;
using Neotales.KeePass.Otp;

using var database = await KdbxFile.LoadAsync(stream, password);
var entry = database.FindEntryByPath("accounts/alice")!;

if (KeePassXcOtp.IsPresent(entry))
{
    using var otp = KeePassXcOtp.Read(entry);
    var code = Totp.Generate(otp!.Parameters, DateTimeOffset.UtcNow);
}
```

`Read` returns `null` when the entry has no `otp` field, and throws when it has
one this package will not hand back:

- The field is **unprotected**. An unprotected `otp` field stores the shared
  secret in the document without the protection the client expects, and reading
  it silently would return a secret the database does not actually protect.
- The value is not a well-formed `otpauth://` URI, or it carries HOTP
  parameters. KeePassXC writes only TOTP, and a URI with HOTP parameters is an
  enrolment an authenticator would show a code for that the server would not
  accept.

## Writing an enrolment

```csharp
using var otp = OtpUri.Parse("otpauth://totp/Example:alice@example.test?secret=MZXW6YTBOI======");
KeePassXcOtp.Write(entry, otp);
```

The field is always written protected, because that is the only form KeePassXC
reads. Writing a value that carries HOTP parameters is refused rather than
written in a form the client will not use.

## What it does not do

- It does not read the KeePass legacy `otpauth` key-derivation scheme, nor
  KeePassXC's `BinaryKey` and `BinarySeed` encodings.
- It does not generate a code. That is `Totp` and `Hotp` in
  `Neotales.KeePass.Otp`, and keeping it there is what lets that package be used
  without a password manager at all.
- It does not touch any database version before KDBX 4, because the field it
  reads is a KeePassXC 4.x convention.

## Support policy

Security issues are handled as they are for the rest of this repository: report
them privately rather than in a public issue.

The convention this package implements is KeePassXC's, and a database that
KeePassXC cannot read an enrolment back out of is treated as a defect in this
package.

## Licence

MIT. See [`LICENSE.md`](../../../LICENSE.md).
