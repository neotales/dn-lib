# Neotales.Ansi

ANSI escape sequences for terminal output, colour depth detection, and the
Windows console switch that makes escape sequences work at all.

## What it does

- **`Ansi`** is a static class of helpers that take a string and return a string
  with escape sequences around it, or a bare string when the current
  `AnsiSettings` says the terminal cannot render one. Styles (bold, dim, italic,
  underline, and so on), the 16 standard colours, 256 colour indices, and 24 bit
  true colour from an `Rgb`, an `Hsl` or a `DisplayP3` all have a method. The
  `AnsiCodes` class holds the raw sequences, so a caller that wants a sequence
  directly rather than a wrapped string has one.
- **`AnsiDetector`** works out what the current output can render. It reads
  `TERM`, `GNOMESTACK_TERM` and `ConEmuANSI` from the process environment, and it
  turns on `ENABLE_VIRTUAL_TERMINAL_PROCESSING` for the Windows console when
  that flag is not already set.
- **`AnsiSettings`** is the mode and the link rendering flag. `AnsiSettings.Current`
  is a process wide setting that defaults to the result of
  `AnsiDetector.Detect()`, so a library can colour its output without probing
  the terminal itself, and a console application can override it.
- **`AnsiMode`** and **`AnsiDecorations`** are the colour depth and the style
  flag enum.

## What it does not do

- It does not own a terminal. There is no screen buffer, no scrollback, no
  cursor addressing and no repaint; this package writes bytes to whatever
  standard output is attached to.
- It does not replace the console. It enables virtual terminal processing on the
  Windows console, which is a mode flag, and it does not alter window size,
  code page or font.
- It does not measure text. Nothing here knows how wide a character will render,
  so padding with escape sequences is the caller's problem. Colour primitives
  are in
  [Neotales.Colors.Primitives](../Colors.Primitives/README.md), which this
  package references.
- It does not detect capabilities of a remote or embedded terminal. Detection
  reads the local process environment and the local console.

## Usage

```csharp
using static Neotales.Ansi;

Console.WriteLine($"task was {Bold(Green("completed"))}");
Console.WriteLine($"{Rgb24(0xff7b00, "Orange")} you glad you met me?");

// Force a mode when the environment is not telling the truth.
AnsiSettings.Current = new AnsiSettings { Mode = AnsiMode.None };
```

`AnsiSettings.Current` is read on every call, so changing it takes effect for the
next call rather than for a whole buffered document.

## Compatibility

Windows, Linux and macOS. On Windows the package calls `kernel32` directly to
read and write the console mode, and does nothing on a redirected standard
output, where the escape sequences are the caller's problem.

Part of the `core` group, released with
[Neotales.Core](../Core/README.md),
[Neotales.Colors.Primitives](../Colors.Primitives/README.md) and
[Neotales.Versioning](../Versioning/README.md) under the `core-v` tag.
