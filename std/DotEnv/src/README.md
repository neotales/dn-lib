# Neotales.DotEnv

A dotenv (`.env`) file parser and document model. Reading a file keeps the
order, the comments and the quoting of the original, so a file can be parsed,
edited and written back with only the change the caller made in it.

## What it does

- **`DotEnvFile`** is the entry point. It reads content from a `string`, a
  `ReadOnlySpan<char>`, a `Stream`, a file path, or a list of paths, and each
  of those has an asynchronous form. `Parse` and `ParseFile` throw;
  `TryParseFile` and `TryParseFiles` return a `DotEnvResult` that carries the
  document or the error.
- **Optional files.** A path ending in `?` is optional and is skipped when it
  does not exist, which is how `.env` plus an optional `.env.local` is expressed
  without a file existence check at the call site.
- **`EnvDoc`** is the parsed document. `Get`, `Set`, `Remove`, `Keys`,
  `Comments` and the indexer read and write variables; `AddComment` and
  `AddNewline` add structure; `Merge` overlays another document or a
  dictionary; `ToDictionary`, `ToOrderedDictionary` and `ToString` turn it into
  something else; and `Expand` and `ExpandClone` run every value through a
  caller supplied function.
- **Syntax.** Unquoted, `"double"`, `'single'` and `` `backtick` `` values;
  escape sequences in the two quoting styles that process them; multi line
  values inside quotes; and standalone and inline comments. Parsing is character
  by character, so there is no regular expression to backtrack on and no
  catastrophic input.
- **Round trip.** `ToString` writes the document back in `.env` format,
  re-quoting a value when it needs it and keeping an inline comment on the line
  of the variable it belongs to.

## What it does not do

- It does not read the process environment. Nothing here calls
  `Environment.GetEnvironmentVariable`, and no variable in a document is
  populated from the ambient environment unless the caller asks for it.
- It does not expand a reference. `Expand` takes a function, and the expansion
  itself is `Env.Expand` from
  [Neotales.Core](../../core/Core/README.md), which this package does not
  reference.
- It does not run a command substitution, and it does not interpolate a `$VAR`
  in a value while parsing. Both are the expander's job.
- It does not read a configuration store. A `.env` file is a file, and a
  hierarchy of them is the caller's list of paths.
- It does not merge environments. `ParseFiles` merges documents; it does not
  set anything in the process, and it does not layer the file on top of the
  real environment.

## Usage

```csharp
using Neotales.DotEnv;

// From a string, a file, or a list of files where later files win.
// The `?` suffix marks a file that is allowed to be missing.
var doc = DotEnvFile.ParseFiles(".env", ".env.local?", ".env.production?");
var dbUrl = doc.Get("DATABASE_URL");
```

```csharp
using Neotales;
using Neotales.DotEnv;

// Expansion is a callback, so this package does not have to reference Core.
var doc = DotEnvFile.ParseFile(".env");
doc.Expand(value => Env.Expand(value));
```

```csharp
// Parse, change one value, write it back. The comments and the order of every
// other line are the ones the file had.
var doc = DotEnvFile.ParseFile(".env");
doc.Set("API_KEY", "new-value");
await File.WriteAllTextAsync(".env", doc.ToString());
```

```csharp
// A failure as data rather than as an exception.
var result = DotEnvFile.TryParseFile(".env");
if (!result.IsOk)
{
    Console.WriteLine(result.Error?.Message);
}
```

## Compatibility

Windows, Linux and macOS. No native code, no platform specific behaviour and no
third party dependency. The parser is a character scanner, so a file is read the
same way everywhere.

Part of the `io` group, released with
[Neotales.Secrets](../Secrets/README.md) and
[Neotales.Secrets.Keyring](../Secrets.Keyring/README.md) under the `io-v` tag.
