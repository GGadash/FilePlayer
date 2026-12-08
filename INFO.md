# FilePlayer - FP/MFSP (Multi-media File Slide Player) by Gadash

FilePlayer is a file player that works like a media player while combining documents, images, video, audio and web pages into a mixed-file slideshow for display or presentation.

## Supported content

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

## RC testing limits

This is a release candidate. Functional checks cover playback logic, cache cancellation/reuse, text/Markdown rendering, themes, agreement state and selected focused hotkeys. Development-PC format results are fixture-specific. Physical multi-monitor/DPI/hotplug combinations, Windows 10/clean-PC installation, long-duration A/V synchronisation and unusual/protected Office documents remain unverified. Secondary web displays use snapshots rather than independent interactive browsers. Native third-party windows retain their own controls and limitations.

## Credits, licence and support

**Vibe Coded by [Gadash](https://github.com/GGadash)** using AI-assisted Vibe Coding with **OpenAI ChatGPT Codex**, including Sol, Terra and other available models.

FilePlayer source is under the [MIT licence](LICENSE). Public acknowledgement is welcome, not required; preserve the copyright and licence notice as MIT requires. Third-party components and sample content retain their applicable terms. Credits include Markdig (Alexandre Mutel, BSD-2-Clause), .NET/WPF, WebView2, Windows media/imaging/PDF APIs and separately installed Microsoft Office. See [full notices](THIRD_PARTY_NOTICES.md).

[Support Gadash on Ko-fi](https://ko-fi.com/gadash) · [FilePlayer on Ko-fi](https://ko-fi.com/s/84409514b4)

Review the [Disclaimer](LEGAL_DISCLAIMER.md), [Terms](TERMS_OF_USE.md) and [Privacy Notice](PRIVACY_NOTICE.md). First launch asks for acceptance. Settings reopens the notice; withdrawing requires two confirmations and closes the app.

[User guide](WIKI.md) · [Release notes](RELEASE_NOTES.md)

![Earlier interface screenshot](screenshot/MFSP-Screenshot-S.png)
