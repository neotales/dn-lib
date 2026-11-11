# Third party notices

`Neotales.ClearScript` is MIT licensed. It does not carry any third party source
code: everything below arrives at run time as a NuGet dependency, resolved by the
consumer's own restore, exactly as any other package dependency would be. This file
records what those dependencies are and under what terms they are available, because
a consumer redistributing this package inside a product needs to know.

Every version below is declared once, in `eng/Directory.Packages.props`, and is
pinned to the release this package was built and tested against.

## Microsoft ClearScript

| Package | Version | Licence |
| --- | --- | --- |
| `Microsoft.ClearScript.V8` | 7.5.1.1 | MIT |
| `Microsoft.ClearScript.Core` | 7.5.1.1 | MIT (transitive) |
| `Microsoft.ClearScript.V8.IcuData` | 7.5.1.1 | MIT (transitive) |
| `Microsoft.ClearScript.V8.Native.linux-x64` | 7.5.1.1 | MIT and BSD-3-Clause |
| `Microsoft.ClearScript.V8.Native.win-x64` | 7.5.1.1 | MIT and BSD-3-Clause |
| `Microsoft.ClearScript.V8.Native.osx-x64` | 7.5.1.1 | MIT and BSD-3-Clause |
| `Microsoft.ClearScript.V8.Native.osx-arm64` | 7.5.1.1 | MIT and BSD-3-Clause |

The MIT licence text, in full:

```
MIT License

Copyright (c) Microsoft Corporation
All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The authoritative copy, which is what the licence obligations attach to, ships inside
each package as `License.txt` and `licenses/ClearScript/License.txt`. Upstream:
<https://github.com/microsoft/ClearScript>.

## V8

The JavaScript engine ClearScript embeds. It is not part of the managed package: it
ships as one NuGet package per runtime identifier, and this package references the four
identifiers the CI matrix proves.

| Package | Version | Licence |
| --- | --- | --- |
| V8, through the four `Microsoft.ClearScript.V8.Native.*` packages | 7.5.1.1 | BSD-3-Clause |

V8 is BSD-3-Clause:

```
Copyright 2006-2011, the V8 project authors. All rights reserved.
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

  * Redistributions of source code must retain the above copyright
    notice, this list of conditions and the following disclaimer.
  * Redistributions in binary form must reproduce the above
    copyright notice, this list of conditions and the following
    disclaimer in the documentation and/or other materials provided
    with the distribution.
  * Neither the name of Google Inc. nor the names of its
    contributors may be used to endorse or promote products derived
    from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

V8 also carries the licences of the externally maintained libraries it embeds. Those
are shipped verbatim inside each native package, in full and unmodified:

- `licenses/V8/LICENSE` — the V8 licence above, and the list of the externally
  maintained libraries the engine incorporates
- `licenses/V8/LICENSE.v8` — the copyright notice of the V8 authors
- `licenses/V8/LICENSE.fdlibm` — the fdlibm licence
- `licenses/V8/LICENSE.strongtalk` — the StrongTalk licence

Read those files rather than this summary for anything that matters: this file records
which licences apply, and the packages are where the text of record lives. Upstream:
<https://chromium.googlesource.com/v8/v8>.

## ICU

`Microsoft.ClearScript.V8.IcuData` carries the ICU data V8 uses for `Intl`. It is
redistributed under the Unicode licence, which the package ships as
`licenses/V8/LICENSE` alongside the V8 text above. Upstream: <https://icu.unicode.org>.

## Why the natives are referenced rather than left to the consumer

`Microsoft.ClearScript.V8` contains no native code. A consumer who installs only this
package gets the engine, and fails with a `TypeLoadException` the first time a
`V8ScriptEngine` is constructed. Referencing the native package for the consumer's own
platform would fix that, at the cost of a line of setup in every consuming application
and a failure that lands in production rather than in a build.

So the published package references all four supported identifiers and carries them
itself. The trade-off is package size: the natives are tens of mebibytes each, and a
consumer who only needs one platform downloads the other three as well. That is a
deliberate choice, and it is recorded in the compatibility table at
[`clearscript/clearscript/docs/compatibility.md`](../../docs/compatibility.md) with the
identifiers this package claims to support.

## Nothing else

There is no other third party code in this package. The test project is never packed,
so its dependencies never reach a consumer.
