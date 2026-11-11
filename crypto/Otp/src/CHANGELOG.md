# Neotales.KeePass.Otp changelog

All notable changes to this package are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package
follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added

- The package. `Hotp` and `Totp` generate and verify one-time passwords,
  `OtpParameters` and its two derived types carry the secret and the parameters,
  and `OtpSecret` holds the shared secret.
- RFC 4226 HOTP and RFC 6238 TOTP, over HMAC-SHA-1, HMAC-SHA-256 and HMAC-SHA-512,
  with six or eight digits.
- `OtpUri` reads and writes the `otpauth://` Key Uri Format, refusing an unknown
  parameter, a repeated parameter, a label with two issuer separators, and an
  issuer that disagrees between the label and the query.
- `OtpSecret.FromBase32` and `ToBase32`, with a strict RFC 4648 decoder that
  refuses a non-canonical length, wrong padding and non-zero trailing bits.

### Not included

- The OATH `hotp` and `totp` authentication modes, which are a protocol above
  this one and not implemented here.
- QR code encoding, so a caller has to render the `otpauth://` URI itself.
