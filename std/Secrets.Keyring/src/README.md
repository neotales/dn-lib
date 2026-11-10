# Neotales.Secrets.Keyring

The operating system credential stores behind one interface: the Windows
credential manager, the macOS keychain, and libsecret on Linux. A secret is
written once under a service and an account, and the operating system keeps it
in the place a user expects to find it when they go looking.

## What it does

- **`Keyring`** is the entry point. It resolves the vault for the platform on
  first use and holds it, so a caller does not branch on the operating system.
  `IsOsSupported` says whether there is a store to talk to before a caller
  commits to one, and `Vault` exposes the `IKeyring` behind it for a consumer
  that wants the interface rather than the statics.
- **Five operations.** `SetSecret` writes, in a string form and a byte array
  form; `GetSecret`, `GetSecretAsBytes`, `GetSecretAsChars` and
  `GetSecretAsSecureString` read, in the shapes a caller tends to want;
  `DeleteSecret` removes; and `ListSecrets` returns every account stored under
  a service.
- **Service and account are the key.** Every operation is addressed by a
  service name and an account name, which is the pair the operating system
  stores the credential under. `ListSecrets` takes the service half, so a
  consumer can discover the accounts it has stored and then read each one.
- **`KeyringRecord`** is a service, an account, and the secret when the store
  returned it. A binary secret is stored under a prefixed, base64 encoded
  attribute so a round trip returns the same bytes rather than a lossy string.
- **The three platform implementations are separate.** `WinOsSecretVault` binds
  `advapi32`, `DarwinOsSecretVault` binds the Security framework, and
  `LinuxOsSecretVault` binds libsecret over GLib's containers. Each is behind
  the same interface, so there is one contract to reason about and three
  bindings to audit.

## What it does not do

- It does not generate or mask a secret. That is
  [Neotales.Secrets](../Secrets/README.md), which this package does not
  reference.
- It does not choose which store a secret belongs in, and it does not fall back
  to a file when there is no store. `IsOsSupported` is false on a platform this
  package does not bind, and `Vault` throws `PlatformNotSupportedException`
  there rather than pretending.
- It does not manage access. A store that is locked, or a session with no Secret
  Service behind it, is the operating system's answer, not something this
  package works around. On Linux a locked collection surfaces as
  `OsSecretException` with the GLib error the service returned.
- It does not run on a headless Windows session. The Windows credential manager
  needs an interactive logon, so `WinOsSecretVault` is not usable from a service
  or a CI agent running as a non-interactive account.
- It does not migrate anything between stores. A secret written on one platform
  is not readable on another.

## Usage

```csharp
using Neotales.Secrets;

if (!Keyring.IsOsSupported)
{
    throw new InvalidOperationException("no credential store on this platform");
}

Keyring.SetSecret("my-service", "my-account", "some secret");
var secret = Keyring.GetSecret("my-service", "my-account");
```

```csharp
// List what is stored under a service, then read one entry.
foreach (var record in Keyring.ListSecrets("my-service"))
{
    Console.WriteLine($"{record.Service}/{record.Account}");
}
```

```csharp
// Bytes go in as bytes and come back as bytes, through a prefixed attribute.
var key = new byte[] { 1, 2, 3, 4, 5 };
Keyring.SetSecret("my-service", "my-account", key);
var roundTripped = Keyring.GetSecretAsBytes("my-service", "my-account");
```

```csharp
// The interface, for a consumer that wants to supply its own store.
IKeyring vault = Keyring.Vault;
```

## Compatibility

Windows, Linux and macOS, one store per platform, selected at first use.

The three stores differ in what they need from the process, and the difference
is worth knowing before a test fails:

| Platform | Store | Needs |
| --- | --- | --- |
| Windows | credential manager (`advapi32`) | an interactive logon; a non-interactive session cannot use it |
| macOS | keychain (Security framework) | a login keychain that is unlocked |
| Linux | libsecret over GLib | a Dbus session bus with a Secret Service behind it, and an unlocked collection |

`IsOsSupported` is true on all three. It says the platform is bound, not that
the store will answer: a Linux session with no Secret Service, or one whose
collection is locked, is a runtime failure rather than an unsupported platform,
and it surfaces as an `OsSecretException` carrying the GLib error.

Part of the `io` group, released with
[Neotales.DotEnv](../DotEnv/README.md) and
[Neotales.Secrets](../Secrets/README.md) under the `io-v` tag.
