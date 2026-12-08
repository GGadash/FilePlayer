FilePlayer - FP/MFSP (Multi-media File Slide Player) by Gadash

# FilePlayer Credits and third-party notices

## FilePlayer licence

FilePlayer's own source code and project documentation are released under the
[MIT License](LICENSE). Attribution is not required by the MIT License, but is
welcome. The copyright and licence notice must remain with copies or substantial
portions of the software.

## Development credits

**Vibe Coded by [Gadash](https://github.com/GGadash)** with AI-assisted vibe
coding using **OpenAI ChatGPT Codex** and its available models, including
**Sol**, **Terra** and others. The project also uses conventional development,
testing and Windows tooling. AI assistance does not replace human review,
validation or responsibility for releases.

## Runtime and platform components

| Component or service | How FilePlayer uses it | Licence and attribution position |
| --- | --- | --- |
| Microsoft .NET | Builds and runs the WPF application. | Distributed and licensed by Microsoft under its applicable terms. |
| Microsoft WebView2 Runtime | Shows local HTML and HTTP/HTTPS web content. | The package carries the WebView2 licence and notice files when distributed. See the `licenses` folder in a portable package. |
| Windows media and imaging components | Decodes supported audio, video and image files. | Supplied by Windows or separately installed software; governed by the applicable Microsoft or supplier terms. FilePlayer does not copy or bundle codec packs or codec DLLs. |
| Microsoft Word, Excel and PowerPoint | Read-only native document, workbook and slideshow adapters when installed. | A separately licensed Microsoft product; FilePlayer does not redistribute it. |
| Windows PDF support | Renders PDF pages through Windows APIs. | Governed by the installed Windows components and their terms. |

## Media and format support

FilePlayer recognises a range of media, image, PDF, PowerPoint, HTML and URL file
extensions. Recognition does not mean a file will decode on every computer: the
actual container, codec, installed Windows component and hardware can matter.
No FFmpeg build, third-party codec pack, proprietary decoder or copied media DLL
is currently bundled with FilePlayer. If that changes, this file and the portable
package notices must be updated with the exact component, version, licence,
redistribution rights and required attribution.

Users remain responsible for the media they present, the rights to use it, and
any separately installed codecs or tools. See `INFO.md` and `WIKI.md` for
compatibility guidance.

## Markdown renderer

Markdig 0.37.0 by Alexandre Mutel (https://github.com/xoofx/markdig), BSD-2-Clause. Used to render Markdown into HTML; not a media codec. The full copyright, redistribution conditions and disclaimer are shipped in licenses/Markdig-LICENSE.txt. These notices remain required independently of FilePlayer's MIT licence.

## Development tools
.NET SDK/C# compiler, WPF and Windows SDK APIs are used to build and test the app. PowerShell runs build/package scripts; Python generates test fixtures and icons; Git manages source locally. These development tools are not bundled as part of the app. Their own licences apply separately. OpenAI ChatGPT Codex is credited above; no ownership of those tools is claimed.
