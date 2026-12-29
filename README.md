# LXLineShoal

**0.1.1**  Updated window colors. Your files and saved preferences keep their existing format.


[Read in Simplified Chinese](README.zh-CN.md) · [Testing](docs/testing.md) · [Release notes](CHANGELOG.md)

Search a hand-picked set of text files from different folders. Save the paths for later, inspect matching lines in context and export one report with source locations.

![English results from two logs with the same name and a handover note](docs/preview.png)

## Run on Windows

1. Choose **LXLineShoal-Windows-x64.zip** for Windows x64 with .NET Framework 4.8 or later. **LXLineShoal-Source.zip** is for building the program.
2. Compare the downloaded file with the corresponding entry in **SHA256SUMS.txt**. For example, run `Get-FileHash .\LXLineShoal-Windows-x64.zip -Algorithm SHA256` in Windows PowerShell from the download folder. Use a trusted copy of the checksum list.
3. Select **Extract All**, choose a local folder and double-click **LXLineShoal.exe**. The program is unsigned. Windows may show a warning. Check the file's origin before running it. Installation and administrator access are unnecessary.
4. The first session opens in English. The top-right buttons switch between English and Simplified Chinese immediately. Only your explicit language choice is remembered. Native file dialogs may use the Windows language.

## Search and reuse a set

- Drop files into the window or choose **Add files** again for each folder. Files with the same name in different folders stay separate.
- Enter a word or phrase and press **Enter**. Each search reads the files again. **Match case** selects case-sensitive comparison. **Esc** cancels a running search and discards partial results.
- Each matching line appears once, with the first occurrence highlighted and one line on either side when available. The small marks below a file show the positions of retained lines. Select a file to filter, then **Show all files** to reset.
- Use **File info** for the full path and status. Select a result and choose **Full text** or press **Enter** to see the complete context. Long previews are shortened.
- **Save scope** writes a version header and full file paths to a UTF-8 `.shoal` file. **Open scope** shows the paths for review before replacing the current list. Search again to read current contents. If a file moved, remove its missing entry, add the new file and save the revised scope. Removing an entry leaves the original file alone.
- **Export all** writes a UTF-8 text report for the entire search, even with a file filter active. It includes the query, full paths, one-based line numbers, matching text, context and skipped files. Choose a new output filename. Check warnings and retained counts before sharing.
- **F1** opens help. **Ctrl+N** adds files, **Ctrl+O** opens a scope, **Ctrl+S** saves one and **Ctrl+F** focuses the search box.

## Boundaries

| Item | Behavior |
| --- | --- |
| Files | Up to 256 files on fixed or removable local drives. Standard drive paths under 260 characters. No directory traversal, network paths, reparse points or offline placeholders. Paths are compared without case. |
| Text | Strict UTF-8 with or without a BOM, or UTF-16 LE/BE with a BOM. Files with invalid encoding, binary indicators such as NUL, or read errors are skipped as a whole. Binary detection is heuristic. Convert legacy encodings to UTF-8 first. |
| Size | Up to 256 MiB per file and 65,536 UTF-16 units per line. An oversized file or line skips that file. |
| Search | Literal single-line query up to 512 UTF-16 units. No regular expressions, index or background monitoring. Close active writers or search a snapshot if a log is locked. |
| Results | Counts continue after the preview and export budget of 10,000 lines or about 8 million UTF-16 units of context. A warning identifies partial output. Narrow the search to recover omitted rows. |

## Privacy and removal

The program uses no online service. A scope contains paths only. Reports contain source text. Protect both files accordingly. The application saves no recent-file history, query history or index. Windows may maintain its own dialog history.

To remove the program, close it and delete its extracted folder. To reset the language, delete `%LOCALAPPDATA%\LXLineShoal\language.txt`. Manage saved scopes and reports separately.

## Build

From the source root in 64-bit Windows PowerShell 5.1, run the following commands.

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\tests\verify.ps1 -Exe .\bin\LXLineShoal.exe
```

The build uses the installed .NET Framework compiler and WPF. The output is a single `bin\LXLineShoal.exe`. See [testing](docs/testing.md) for verification details.

[MIT license](LICENSE) · [Rights](RIGHTS.md)
