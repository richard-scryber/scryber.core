# AES-256 encryption (tracker n63) - engine facts for the v10 Help

From the Scryber Core Engine session, 15 December 2026, for Documentation. Branch `feature/v10-aes256` (not released). These facts are checked; anything not listed here is not yet claimed.

## What it is

- A document with a password or restrictions can be encrypted with **AES-256** (the PDF 2.0 standard security handler, version 5 revision 6), as well as the existing RC4 40-bit and 128-bit.
- AES-256 files start `%PDF-1.7` and declare Adobe extension level 8, which is how Acrobat X and later write them.
- It works the same in the browser (Paperwork Viewer and Designer, WebAssembly) as on a server: the engine carries its own AES for the browser, checked against the published FIPS 197 and SP 800-38A test values and against .NET's AES.
- Every string and stream has its own random 16 byte starting value; the file key is random. Nothing about the password leaves the device.

**Not yet decided or built (part 4, on hold):** AES-256 as the default, the `print-encryption` meta value for it, and the random owner password for restrictions-only documents. Don't document these until Richard releases the hold.

## Reader results (checked by Richard and the engine session, 15 December)

Test files: `~/Documents/Scryber Test Output/AES256/`.

| File | Preview (macOS) | Chrome | Firefox | Acrobat | pdf.js 2.14 (Viewer) | qpdf |
|---|---|---|---|---|---|---|
| User + owner password, copying blocked | Opens with either; copying blocked for the user password | Same | Same | Same | Same | Valid |
| Owner password only, printing blocked | Opens; asks for the owner password to print | Opens; asks for the owner password to print | Opens; **prints without a password** (see below) | Opens; printing not available | Opens; reports printing not allowed | Valid |
| Non-ASCII user password (`pässwörd`) | **Password refused** (see below) | Opens | Opens | Opens | Opens | Opens |
| Uncompressed, passwords only | Opens with either | Same | Same | Same | Same | Valid |
| RC4 128-bit (unchanged) | Opens | - | - | - | Opens | Valid |

## Things the Help must say, and must not say

1. **Restrictions are a request, not a lock.** "No printing", "no copying" and the rest are honoured by readers that choose to: Firefox ignores them by default (its `pdfjs.enablePermissions` setting is off). Anyone who can open the file can use a reader that ignores them. Only a **user (open) password** keeps people out of the content. This is true of every PDF tool. Never describe restrictions as protection or security.
2. **Passwords in Preview.** macOS Preview refuses an AES-256 password that has accented or other non-ASCII characters, even on files made by other tools (qpdf), so it is an Apple limitation. Chrome, Firefox and Acrobat accept them. Advise plain letters, numbers and symbols if readers will use Preview.
3. **Older readers.** AES-256 needs Acrobat X (2010) or later; Acrobat 9 and earlier cannot open it. Current Chrome, Edge, Firefox, Safari/Preview and Acrobat all can. RC4 128-bit stays available for very old readers (Richard's decision: the Designer offers an "older readers (RC4)" choice).
4. **Password characters.** AES-256 passwords can use any Unicode characters (normalised the standard SASLprep way) and up to 127 bytes as UTF-8. RC4 passwords are Latin-1 only, first 32 characters. In the browser the normalisation step is not available, so a non-ASCII password is used exactly as typed (a trace-log warning says so); ASCII passwords are identical everywhere.
5. **Marketing:** no "AES-256" or "strong encryption" claim until v10 ships with it. Until then the encryption is RC4.
