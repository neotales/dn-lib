# Neotales.Colors.Primitives

Colour values and colour space conversions, as immutable structs, with no
terminal, console or rendering dependency.

## What it does

- **Channel types.** `Rgb`, `Rgba` and `Argb` hold 8 bit channels, `Color` holds
  four 8 bit channels, and `Alpha` holds a single value in `[0, 1]` with
  conversions to and from `double` and `byte`. `Hex` and `Hexa` parse and format
  the `#RRGGBB` and `#RRGGBBAA` forms, including the three digit shorthand.
- **Wide gamut types.** `DisplayP3`, `Rec2020` and `AdobeRgb` hold three
  floating point components in `[0, 1]`.
- **Perceptual types.** `Hsl` and `Hwb` (hue in degrees, the rest in `[0, 1]`),
  and `Lab`, `Lch` and `Oklch`.
- **Conversions.** `ColorSpaceConversions` holds the `ToX` extension methods
  between those types, and `ColorExtensions.To256Color` maps an `Rgb` to the
  nearest index in the xterm 256 colour palette.
- `IRgb`, `IRgba` and `IArgb` are the shared interfaces, so a consumer can take
  a colour of unknown concrete type and still read its channels.

## What it does not do

- It does not touch a terminal. There is no ANSI, no escape sequence and no
  console capability detection here; that is
  [Neotales.Ansi](../Ansi/README.md), which builds on this package.
- It does not render, draw or blend. There is no alpha compositing and no
  gradient.
- It does not manage colour profiles, read an ICC file or apply a colour
  management transform. The wide gamut conversions are fixed matrix maths, not
  profile driven.
- It does not cover every pair of spaces. Only the conversions listed in the
  public surface exist; there is no `ToLab` from `DisplayP3`, for example.
  Convert through `Rgb` when there is no direct method.

## Usage

```csharp
using Neotales.Colors;

var rgb = new Rgb(255, 128, 64);
var hex = new Hex(rgb.R, rgb.G, rgb.B);

Hexa.TryParse("#0F66F3CC", out var hexa);
var rgba = new Rgba(hexa.R, hexa.G, hexa.B, (byte)hexa.A);

var lab = rgb.ToLab();
var backToRgb = lab.ToRgb();

var p3 = rgb.ToDisplayP3();
var index = rgb.To256Color();
```

`Hex` and `Hexa` have `Parse` and `TryParse`; `Parse` throws `FormatException`
on text it does not accept, and `TryParse` returns false.

## Compatibility

This package is a library of values. It has no operating system specific code, no
native dependency and no I/O, so it behaves the same on every platform.

Part of the `core` group, released with
[Neotales.Core](../Core/README.md), [Neotales.Ansi](../Ansi/README.md) and
[Neotales.Versioning](../Versioning/README.md) under the `core-v` tag.
