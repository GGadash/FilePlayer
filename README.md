# FilePlayer - FP/MFSP (Multi-media File Slide Player) by Gadash

FilePlayer is a file player that works like a media player while combining documents, images, video, audio and web pages into a mixed-file slideshow for display or presentation.

## 0.14.0-rc.1 — Windows x64 portable

Download the ZIP from [Releases](https://github.com/GGadash/FilePlayer/releases/tag/v0.14.0-rc.1), extract the whole folder, then run `FilePlayer.exe`. The .NET runtime is included. Microsoft Edge WebView2 Runtime and suitable Windows codecs are still required; Office formats need their corresponding installed desktop applications.

The ten-file demo playlist loads by default. `Demo/Demo.mfsp.json` references `Demo/Media/` using relative paths. Replace it in Setup or save your own startup playlist. Test-only fixtures are not bundled.

![FilePlayer interface (earlier screenshot; current UI has refinements)](screenshot/MFSP-Screenshot-S.png)

## Features

- Auto or manual progression, looping, enabled/disabled rows, drag ordering, grouping and per-entry timing/zoom.
- Primary/extended displays, independent window modes and presenter preview.
- Format-aware playback bar, editable shortcuts and content interaction lock.
- Dark/light/system themes and adjustable interface size.
- Adaptive image/PDF/web reuse and background warming, with low-memory cleanup.

## Formats

| Group | Formats / requirements |
| --- | --- |
| Presentations and paged documents | PDF; PPT/PPTX/PPS/PPSX through installed desktop PowerPoint |
| Documents and text | DOCX through installed Word; TXT/TEXT; MD/MARKDOWN rendered with Markdig; optional INFO/NFO/LOG and custom plain-text extensions |
| Tables and data | XLSX through installed Excel; CSV/TSV as opt-in plain text |
| Images | JPG/JPEG/JFIF, PNG, BMP, TIFF, GIF, ICO, WDP/JXR, HEIC/HEIF, WebP, AVIF |
| Video | MP4/M4V, WMV, AVI, MOV, MKV, WebM, MPEG/MPG, M2TS/MTS/TS, 3GP/3G2, OGV, FLV |
| Audio | M4A, MP3, WAV, WMA, AAC, FLAC, OGG, Opus, AIF/AIFF, AC3 |
| Web | HTTP/HTTPS, HTML/HTM/XHTML, URL shortcuts; WebView2 required |

Recognised extensions are candidates, not a guarantee of decoding. Windows codecs and installed applications determine actual support. Optional TEX/BIB/STY/CLS display source text only; LaTeX typesetting and general custom-app routing are deferred.

## Help and feedback

[Quick help](HELP.txt) · [User guide](WIKI.md) · [GitHub Wiki](https://github.com/GGadash/FilePlayer/wiki) · [Release notes](RELEASE_NOTES.md) · [Discussions](https://github.com/GGadash/FilePlayer/discussions) · [Report an issue](https://github.com/GGadash/FilePlayer/issues)

## Build from source

Windows and .NET SDK 10.0.404 (or a compatible patch) are required. Run `./BUILD.ps1` in PowerShell. It restores packages, runs core checks and creates `artifacts/preview/FilePlayer.exe`. `./PACKAGE_PORTABLE.ps1` creates a self-contained Windows x64 ZIP. Native smoke suites are in `tests`; focus-sensitive modes require an uninterrupted desktop.

## RC testing limits

This is a release candidate. Functional checks cover playback logic, cache cancellation/reuse, text/Markdown rendering, themes, agreement state and selected focused hotkeys. Development-PC format results are fixture-specific. Physical multi-monitor/DPI/hotplug combinations, Windows 10/clean-PC installation, long-duration A/V synchronisation and unusual/protected Office documents remain unverified. Secondary web displays use snapshots rather than independent interactive browsers. Native third-party windows retain their own controls and limitations.

## Credits, licence and support

**Vibe Coded by [Gadash](https://github.com/GGadash)** using AI-assisted Vibe Coding with **OpenAI ChatGPT Codex**, including Sol, Terra and other available models.

FilePlayer source is under the [MIT licence](LICENSE). Public acknowledgement is welcome, not required; preserve the copyright and licence notice as MIT requires. Third-party components and sample content retain their applicable terms. Credits include Markdig (Alexandre Mutel, BSD-2-Clause), .NET/WPF, WebView2, Windows media/imaging/PDF APIs and separately installed Microsoft Office. See [full notices](THIRD_PARTY_NOTICES.md).

[Support Gadash on Ko-fi](https://ko-fi.com/gadash) · [FilePlayer on Ko-fi](https://ko-fi.com/s/84409514b4)

Review the [Disclaimer](LEGAL_DISCLAIMER.md), [Terms](TERMS_OF_USE.md) and [Privacy Notice](PRIVACY_NOTICE.md). First launch asks for acceptance. Settings reopens the notice; withdrawing requires two confirmations and closes the app.
