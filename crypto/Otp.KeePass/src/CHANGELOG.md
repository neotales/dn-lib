# Neotales.KeePass.Otp.KeePass changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `KeePassXcOtp` reads and writes KeePassXC's protected `otp` entry
  field, turning it into the format-independent
  [`Neotales.KeePass.Otp`](https://www.nuget.org/packages/Neotales.KeePass.Otp)
  enrolment and back.

### Not included

- The KeePass legacy `otpauth` key-derivation scheme, and KeePassXC's
  `BinaryKey` and `BinarySeed` encodings. A KDBX 3 entry that carries one of
  those is not an enrolment this package will hand back.
