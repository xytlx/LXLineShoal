# Testing LXLineShoal 0.1.0

Use a local fixed drive with a short, writable temporary path. The tests
create synthetic files including a 257 MiB length-limit fixture and a
33.6 MB log. Allow 400 MiB of free space. No internet or package manager
is needed.

## Rebuild and verify

From the extracted source root in 64-bit Windows PowerShell 5.1, run the
following commands. Each invocation uses a new STA process.

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\tests\verify.ps1 -Exe .\bin\LXLineShoal.exe
```

For a distribution test, replace the value of `-Exe` with the path of the
extracted executable. Use only a build you trust. The script loads and
executes the assembly, checks its architecture and version, and runs 40
assertions. Expect exit code 0 and `PASS LXLineShoal`. The legacy system
compiler embeds build-specific metadata, so compare behavior and source
provenance when rebuilding. Compare file hashes against the manifest for
the original distribution.

## Coverage

- Search two logs with the same name, test case sensitivity, both marked
  UTF-16 byte orders, UTF-8, Chinese, blank files, mixed CR/LF boundaries,
  neighbors and line numbers. The 420,002-line fixture has matches on the
  first and last lines, with no final newline.
- Verify duplicate handling, locked files, a late invalid byte, binary
  content, a long line, an oversized file, the retained-row limit and
  exact counts beyond that limit.
- Save a path-only scope, reject a network path without accessing it,
  cancel and confirm the review, move one file, check omissions, export
  reports in both languages and reject a source as a report destination.
- Instantiate the actual WPF workspace with temporary preferences. Raise a
  routed file-drop event using an in-memory data object. Exercise button
  handlers, real async work and cancellation, file filters, source details,
  full context, editing and rescanning, empty results, removal and clearing.
- Exercise English first use with a Chinese UI culture, language changes
  during search and selection, reopen, invalid preferences and unwritable
  storage. Render the controls offscreen at 1240 × 770 and 924 × 520 device
  independent pixels. No window is shown by the script. It neither reads nor
  writes the clipboard. Temporary test input is deleted on exit.

The offscreen test does not automate the Windows file picker, physical
mouse drags, a screen reader, or an installer. Review those interactions
separately if needed. For a manual check, drag two self-created text files
from different folders, confirm their paths, save the scope, move one file
and reopen. Verify the missing entry, replace it, repeat the search, then
compare the resulting report against the originals.

## Repeat-search comparison

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\tests\compare.ps1 -Exe .\bin\LXLineShoal.exe
```

The optional comparison creates eight folders containing one UTF-8 log
each, with the same filename and one matching line per file. It times
reading and inspecting a stored scope plus searching, alongside reading
a plain list and running Windows PowerShell Select-String with literal
matching and one line of context. One warm-up precedes ten measured
iterations in alternating order. Both methods must return eight matches.
Timings exclude manual selection, path confirmation and rendering. They
vary by system and workload. Saved scopes reduce repeated picking across
folders. No search speed advantage is assumed.

The development checks ran on Windows 11 x64 build 22631 with .NET
Framework 4.8.1 and Windows PowerShell 5.1. Framework 4.8 alone, other
Windows builds and macOS were not tested.
