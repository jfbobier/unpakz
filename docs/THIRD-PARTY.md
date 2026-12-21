# Third-party notices

ZipCurrent is distributed under the BSD 2-Clause license in `LICENSE`. The Windows applications use .NET Framework 4.8 and a native DLL that links libarchive and zlib-ng. Their license files accompany both portable downloads and the installed app.

The optional setup program uses [NSIS](https://nsis.sourceforge.io/) with zlib compression. NSIS and its zlib module use the zlib/libpng license. Copyright (C) 1999-2026 Contributors.

## RAR5 decoder

The decoding algorithm in `native/src/rar5.cpp` follows the behavior of libarchive's `archive_read_support_format_rar5.c`. The original C# implementation was ported to C++. It uses libarchive's BLAKE2sp through the vendored static library.

The libarchive file is under this licence, reproduced as required:

    Copyright (c) 2018 Grzegorz Antoniak (http://antoniak.org)
    All rights reserved.

    Redistribution and use in source and binary forms, with or without
    modification, are permitted provided that the following conditions
    are met:
    1. Redistributions of source code must retain the above copyright
       notice, this list of conditions and the following disclaimer.
    2. Redistributions in binary form must reproduce the above copyright
       notice, this list of conditions and the following disclaimer in the
       documentation and/or other materials provided with the distribution.

    THIS SOFTWARE IS PROVIDED BY THE AUTHOR ``AS IS'' AND ANY EXPRESS OR
    IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES
    OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED.
    IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY DIRECT, INDIRECT,
    INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT
    NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
    DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
    THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
    (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF
    THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

RARLAB's `unrar` and 7-Zip are external reference programs for conformance testing. No RARLAB source or 7-Zip RAR code is included.

## Test-only tools and packages (not shipped)

| Item | Use | Licence |
|---|---|---|
| RARLAB `rar` / `unrar` 7.x (trial, downloaded separately into `tools/`, git-ignored) | creates RAR fixtures and cross-checks extraction | RARLAB proprietary; not redistributed |
| 7-Zip (`7z`) | creates ZIP files and cross-checks extraction | LGPL / BSD (+ unRAR restriction); not redistributed |
| xunit, xunit.runner.visualstudio | test framework | Apache-2.0 |
| Microsoft.NET.Test.Sdk, coverlet.collector | test host, coverage | MIT |

The RAR archives in `tests/fixtures/` are test fixtures made from synthetic data.

## Vendored: libarchive 3.8.11 (`third_party/libarchive/`)

Source: https://github.com/libarchive/libarchive/releases/tag/v3.8.11, `libarchive-3.8.11.tar.xz`,
SHA-256 `a3dc0872b1b39da34dc18ef1b944f0f11ffd37425d70ae04be679279f1cf43d2` (computed on download; the release's detached signature,
key 659C84C0E23EA1FA97E0B58CC040B508D63D2B36, was **not** verified because no trusted copy of that key is available here).
Unmodified, except that unit tests, docs, contrib, autotools files and `libarchive/test/*` (apart from its `CMakeLists.txt`, which the build
requires) were removed. Used read-side only; `archive_write_disk` is never called (our sink opens every output file).
Licence per its `COPYING`: BSD-2-Clause for the library, with these exceptions that are compiled into our build:
`archive_read_support_filter_compress.c` (3-clause UC Regents), `archive_parse_date.c` (public domain), `archive_blake2*.{c,h}`
(CC0 / OpenSSL / Apache-2.0, our choice), and build scripts with varying terms (CMake files are used as shipped).
The build uses zlib-ng for gzip and ZIP deflate. Optional bzip2, xz, zstd and crypto dependencies are disabled.

## Vendored: zlib-ng 2.2.5 (`third_party/zlib-ng/`)

Source: https://github.com/zlib-ng/zlib-ng/archive/refs/tags/2.2.5.tar.gz, SHA-256 `5b3b022489f3ced82384f06db1e13ba148cbce38c7941e424d6cb414416acd18`
(computed on download). Built in zlib-compatible mode; used by libarchive (gzip, ZIP deflate) and for CRC-32 in the RAR 5 reader. Unmodified except
that tests, docs and CI files were removed. Licence: zlib licence (`third_party/zlib-ng/LICENSE.md`).

## Test data: libarchive's RAR vectors (`corpus/external/`, git-ignored, never committed)

`harness/fetch_corpus.py` decodes libarchive's uuencoded RAR test archives from the pinned libarchive tarball into `corpus/external/libarchive/`
(102 files, BSD-2-Clause test data from the libarchive project; SHA-256 manifest written next to them). They include libarchive's own security
regressions and are only ever opened by the test harness.
