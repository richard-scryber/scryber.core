# AES-256 PDF encryption (tracker n63) - scope

Scope only. No code until Richard schedules it. Written 3 December 2026 by the Scryber Core Engine session, for Richard, copied to the Paperwork Product Owner.

## Richard's decisions (6 December 2026)

1. **Default AES-256** whenever a password or restrictions are set.
2. **The Designer offers an "older readers (RC4)" choice.** Delivery's work; the Product Owner has been told.
3. **9.12.1 ships first**, on its own, for the minor fixes.
4. **AcroForms is definitely in 10.0.** AES-256 is not a rush job.
5. **qpdf installed** for the reader tests (12.4.3, Homebrew).

## Where we are

- The engine writes only the standard security handler with RC4: `PDFEncrypterV1R2` (40-bit) and `PDFEncrypterV2R3` (128-bit, the default). `MD5Managed` made it run in the browser; the cipher is unchanged.
- The file header is `%PDF-1.4` by default (`PDFWriter14.DefaultVersion`).
- When only restrictions are set, the owner password is a `Guid.NewGuid()` (`PDFDocumentRenderOptions`, line 225). It isn't from a cryptographic random source.
- The engine's PDF reader (`PDFFile`) has no decryption at all, for RC4 or anything else.
- **Existing defect, found while scoping:** a password-protected document with the trace log appended (`AppendTraceLog`, `<?scryber append-log?>`) comes out broken. The appended part is written into an encrypted file without being encrypted. macOS reports the file as locked, with copying and printing blocked. Without the log the same document opens correctly. This happens with RC4 today.

## Target

The PDF 2.0 standard security handler, V5 R6:
- AESV3 crypt filter: AES-256-CBC, PKCS#7 padding, a fresh random 16-byte IV at the front of every string and stream.
- One random 32-byte file key, wrapped by the R6 password hash ("algorithm 2.B": SHA-256/384/512 with an AES-128-CBC loop) into `/U`, `/UE`, `/O`, `/OE`, plus `/Perms` (AES-256-ECB).
- A new encrypter beside the existing two, through `PDFEncrypterFactory`, so RC4 stays selectable for old readers.

**Reader support (correction to the brief):** R6 needs Acrobat X (10) or later. Acrobat 9 read the older R5 form, which is deprecated. pdf.js, macOS Preview, current Chrome, Edge and Firefox readers, and qpdf all read R6. The pdf.js part is to be verified (see the test plan).

**Header:** write `%PDF-1.7` with the `/Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 8 >> >>` entry in the catalog, which is what Acrobat X+ writes for R6. A `%PDF-2.0` header is the alternative, but some older tools complain about it.

**Default (confirmed by Richard, 6 Dec):** AES-256 whenever a password or restrictions are set; RC4 128-bit only when asked for by name.

**With PDF/A (n64):** the Strict-throws / Lax-warns rule belongs with n64. `OutputCompliance` has only `None` today, so n63 leaves the check in place for n64 to fill.

## 1. Browser WASM: what works (run, not read from docs)

A Blazor WebAssembly probe, published in Release (trimmed, like the Viewer), run in a browser on .NET 8.0.24, 9.0.13 and 10.0.3. Identical results on all three. The Viewer is on .NET 8.

| Primitive | Browser WASM | Test |
|---|---|---|
| SHA-256, SHA-384, SHA-512 (`HashData` and `Create()`) | **Works** | FIPS 180 "abc" vectors |
| `RandomNumberGenerator` (`GetBytes`, `Create().GetBytes`) | **Works** | distinct non-zero output |
| `Aes.Create()` | constructs, but... | |
| AES-256-CBC, AES-128-CBC, AES-256-ECB (no padding), AES-CBC PKCS#7, `CreateEncryptor` | **Throws `PlatformNotSupportedException`** | SP 800-38A vectors |
| `MD5.Create()` | Throws (why MD5Managed exists) | |
| `string.Normalize(FormKC)` (SASLprep for passwords) | **Throws `PlatformNotSupportedException`** | |

So:
- **AES needs a managed implementation**, the MD5Managed pattern. One class: AES block encrypt and decrypt for 128- and 256-bit keys, with CBC (none/PKCS#7) and ECB. About 300 lines. Use the platform `Aes` where it's supported (desktop and server, where it's hardware-accelerated and constant-time), and the managed one in the browser only (`OperatingSystem.IsBrowser()`). A table-based software AES isn't constant-time. That matters little for writing a PDF on your own device, but it's another reason to use the platform AES everywhere else.
- **Verification:** FIPS-197 appendix C (AES-128 and AES-256), every SP 800-38A F.1 (ECB) and F.2 (CBC) vector, and a differential unit test: thousands of random keys, IVs and lengths, managed against platform AES, on desktop. Same pattern as the MD5Managed tests.
- **SHA-2 needs nothing new.**
- **Password preparation:** R6 passwords are UTF-8, SASLprep-normalised, at most 127 bytes. Normalisation throws in the browser. Plan: normalise where the platform can. In the browser, use the UTF-8 bytes as given, and log a warning only when the password has non-ASCII characters. ASCII passwords are identical either way. The common readers, as far as I know, don't normalise either; the test plan includes a non-ASCII password.

## 2. A sound random source in the browser

`System.Security.Cryptography.RandomNumberGenerator` works on .NET 8, 9 and 10 in the browser (it uses the browser's `crypto.getRandomValues`). Use it for every IV, the file key, the `/Perms` random bytes, and the owner password for restrictions-only files, replacing `Guid.NewGuid()`.

The probe ran on the page's main thread. The Viewer generates in a Blazor worker; `crypto.getRandomValues` exists in workers, but the first test in the Viewer itself must confirm it.

## 3. Does the engine need to READ AES-256 files?

**Not for 10.0.** The engine reads a PDF in three places:
1. Re-opening its own output to append the trace log.
2. `Document.PrependedFile`: a new version (incremental update) of an existing PDF.
3. A PDF used as a frame or `iframe` source.

None of them decrypts today, even RC4. Plan for 10.0:
- (1) When the document is encrypted, skip the appended log and write a warning to the trace log. That fixes the defect above. The alternative, encrypting the appended part, is more work for a debugging feature.
- (2) and (3): if the source file has an `/Encrypt` entry, throw a clear error naming it, instead of writing a broken file.
- Reading encrypted PDFs (RC4 and AES) is a separate later item. The managed AES will have decryption anyway, for the tests, so it would be about 2 days.

## 4. Test plan against real readers

Files from a test template set:
- user and owner password;
- owner password only, with each restriction flag;
- restrictions only (empty user password, random owner), the n49 case;
- non-ASCII text, a non-ASCII password, a large image stream, an embedded font, an embedded file attachment (n49), the metadata stream.

Each file through:
- **pdf.js** 2.14 (the Viewer's) and current, in the browser: opens with the user password, owner password unlocks, restrictions honoured.
- **Acrobat DC** (installed on Richard's Mac): opens, Document Properties > Security shows "AES 256-bit"; restrictions honoured. For the restrictions-only form file, fill the form, open the attachment, save, re-open.
- **macOS Preview / PDFKit**: `isEncrypted`, `unlock`, `allowsCopying`, `allowsPrinting` from a small Swift checker, as used today.
- **qpdf** 12.4.3 `--check`, `--show-encryption` and decrypt-with-password.
- **Chrome's built-in viewer**, as a spot check.
- **Regression:** RC4 40- and 128-bit still selectable and still open everywhere.

Nothing is claimed until this matrix passes.

## 5. Knock-on work and owners

| Work | Owner |
|---|---|
| Engine: managed AES, R6 handler, AESV3 filter, catalog extension, `SecurityType` value and default, random owner password, append-log fix, clear errors for encrypted input, tests | Scryber Core Engine |
| Changelog, engine Help facts (verified by me) | Scryber Core Engine (changelog), Documentation (pages) |
| Paperwork.Core / Extensions: pass the setting through, check nothing hard-codes RC4 128 | Delivery |
| Designer Document properties: security wording ("AES-256") and an "older readers (RC4)" choice (decided 6 Dec) | Delivery |
| CLI: option and help text | Delivery |
| Security page, Marketing claim ("AES-256") | Marketing, after the reader matrix passes |

## 6. Estimate and where it sits

Engine, in working days:

| Part | Days |
|---|---|
| Managed AES + platform routing + vector and differential tests | 1.5 |
| R6 key handling (2.B, U/UE/O/OE, Perms, password preparation) | 1.5 |
| AESV3 filter, Encrypt dictionary, header and catalog extension | 1 |
| API, default, random owner password | 0.5 |
| Append-log fix, clear errors for encrypted input | 0.5 |
| Reader matrix and fixes from it | 1-1.5 |
| **Total** | **about 6-6.5** |

Plus a beta before the release, because a new default changes every protected document.

**What else belongs in 10.0** (my view, Richard decides):
- **Already shipped, not 10.0 items:** the first-glyph bearing fix and the table-row split / over-tall avoid work both went out in 9.12.0 on 30 November.
- **9.12.1 should ship first, as its own release, when Richard lifts the hold.** It's seven small fixes (two expressions in one attribute, bound gradient stop-color and x1, gradients in loops, SvgTemplate, the `<var>` message, SVG `rotate(a cx cy)`), and the Help's known-issue notes are waiting on them. Folding them into 10.0 would hold small, low-risk fixes behind a format change.
- **The open Tidewell items** (inline `<svg>` without xmlns, img in overflow:hidden, a trailing space before an out-of-flow element) are small. They go in 9.12.1 or a 10.0 beta.
- **10.0 itself:** AES-256 as the headline. PDF/A (n64) only if it's scheduled too, because of the conflict rule. The AcroForms branch (`feature/v10-acroforms`) is the big unknown: it has diverged from origin and has 7 stale tests. Richard to decide whether 10.0 waits for it. The parallel-generation performance check is also still on the v10 list from October.
