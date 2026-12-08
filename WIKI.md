# FilePlayer user guide

FilePlayer - FP/MFSP (Multi-media File Slide Player) by Gadash

FilePlayer is a file player that works like a media player while combining documents, images, video, audio and web pages into a mixed-file slideshow for display or presentation.

## Start a show

Extract the portable ZIP, run FilePlayer.exe, review the first-run notice and press Play. The default sample playlist contains the current ten supplied files. Setup imports files/folders, edits paths and URLs, controls enabled rows, sorts/groups/reorders items and saves playlists. Ctrl/Shift selects multiple rows. Save as startup selects your own default playlist.

## Navigate and interact

Right/Left or PageDown/PageUp navigate pages/slides/items without changing Auto/Manual. Ctrl+Right/Left skips files. With interactive content, use Ctrl+Shift+F/B, Ctrl+Shift+Right/Left or Ctrl+Alt+PageDown/PageUp. A selects Auto; M selects Manual; Space pauses/resumes. F11 toggles fullscreen; Escape leaves fullscreen. Settings edits shortcuts.

Ctrl+Alt+Shift+I locks/unlocks content interaction. Unlock for website clicks, typing and Office scrolling; reserved file-navigation shortcuts stay available. Ordinary keys may belong to the active content.

## Audience controls

Play reveals the bar. Move to a bottom corner or bottom-center, or move the pointer quickly, to show it again. Default inactivity timeout is three seconds. Ctrl+Alt+Shift+Menu (or Ctrl+Alt+Shift+C) toggles the bar; Ctrl+Alt+Menu (or Ctrl+Alt+Shift+M) opens the playback menu. Menu means the keyboard context-menu key. Settings adjusts size, opacity, location, timeout and mirrored controls.

Images have slideshow Play/Pause and previous/next file. PDF/PowerPoint add distinct page/slide buttons. Media adds seeking, timeline, volume and mute. Minus/plus adjusts supported visual zoom. Native Office uses its own view controls.

## Displays, timing and zoom

View selects audience displays and primary/extended window modes, and can hide the presenter preview. Extended primary plus all others is the default. Windowed, maximized and borderless fullscreen are available. Closing primary output need not stop extended outputs; Stop ends the show. Settings provides default timing/zoom by type; playlist rows can override them. Fit screen, fit width, fit height, 100% and custom percentages are available for supported renderers.

Web zoom shortcuts: Ctrl+Alt+Shift+0 cycles; 1 fits window; 2 fits width; 3 fits height; 4 selects 100%.

## Office and codec preparation

DOCX/XLSX are working-document formats, not slide-oriented. Export to PDF for predictable presentations. Alternatively, configure Word/Excel reading views, hide toolbars/ribbons and use native zoom. FilePlayer opens supported Office documents read-only; it does not convert them. Missing Office produces guidance to install it or export to PDF.

Windows must decode the actual media/image encoding, not merely recognise its filename. Test each file on the presentation PC. Install only trusted, lawfully distributable codec components or convert a copy to a compatible format. FilePlayer does not bundle an extra codec pack. HEVC and uncommon images can require additional system support. A failed item is skipped; Settings can show a four-second notice first. This does not guarantee recovery from every native decoder failure.

## Loop caching

The next two entries, previous entry and current entry have cache priority. More local images/PDFs warm when RAM allows. Visited web sessions retain content/state without forced navigation; website scripts can still update themselves. First visits need loading. Small media up to 10 MiB warms Windows' shared file cache; large media streams normally. Windows controls residency. Low RAM triggers eviction, and stopping cancels preloading. Clear caches stops playback and releases app caches without deleting browser cookies/disk cache. Office documents are not opened speculatively.

## Privacy, agreements and local files

Settings, acceptance and browser data live in the writable portable folder. A fresh ZIP has no personal settings, saved acceptance or browser profile. Info opens legal documents inside the app with optional external-open and locate-file actions. Agreement withdrawal requires two confirmations and closes the app; the next launch asks again.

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

## RC testing limits

This is a release candidate. Functional checks cover playback logic, cache cancellation/reuse, text/Markdown rendering, themes, agreement state and selected focused hotkeys. Development-PC format results are fixture-specific. Physical multi-monitor/DPI/hotplug combinations, Windows 10/clean-PC installation, long-duration A/V synchronisation and unusual/protected Office documents remain unverified. Secondary web displays use snapshots rather than independent interactive browsers. Native third-party windows retain their own controls and limitations.

## Credits, licence and support

**Vibe Coded by [Gadash](https://github.com/GGadash)** using AI-assisted Vibe Coding with **OpenAI ChatGPT Codex**, including Sol, Terra and other available models.

FilePlayer source is under the [MIT licence](LICENSE). Public acknowledgement is welcome, not required; preserve the copyright and licence notice as MIT requires. Third-party components and sample content retain their applicable terms. Credits include Markdig (Alexandre Mutel, BSD-2-Clause), .NET/WPF, WebView2, Windows media/imaging/PDF APIs and separately installed Microsoft Office. See [full notices](THIRD_PARTY_NOTICES.md).

[Support Gadash on Ko-fi](https://ko-fi.com/gadash) · [FilePlayer on Ko-fi](https://ko-fi.com/s/84409514b4)

Review the [Disclaimer](LEGAL_DISCLAIMER.md), [Terms](TERMS_OF_USE.md) and [Privacy Notice](PRIVACY_NOTICE.md). First launch asks for acceptance. Settings reopens the notice; withdrawing requires two confirmations and closes the app.

![Earlier interface screenshot](screenshot/MFSP-Screenshot-S.png)
