# Third-party notices

OrbitDrop is MIT-licensed (see `LICENSE`). This file lists everything a **release build** redistributes that isn't OrbitDrop's own code. It's updated whenever a dependency is added; each addition needs a licence review first (see `docs/research/00-initial-assessment.md` §6.2).

## Redistributed in release builds

| Component | Version | Licence | Why |
|---|---|---|---|
| .NET Runtime and Windows Desktop (WPF) runtime | 10.0.x | MIT, © .NET Foundation and Contributors | The self-contained build bundles the runtime so users don't need to install .NET. Source: https://github.com/dotnet/runtime, https://github.com/dotnet/wpf. Its own third-party notices: https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT |
| PDFsharp | 6.2.4 | MIT, © empira Software GmbH | PDF tools: merge, split, rotate, compress. Pinned to 6.2.4, the last MIT release (6.5 and later are AGPL-3.0). Source: https://github.com/empira/PDFsharp |
| PDFium (bblanchon.PDFium.Win32) | 157.0.8100 | BSD-3-Clause, © The PDFium Authors; binaries and package Apache-2.0, © Benoît Blanchon | pdfium.dll: opens locked PDFs (AES-256 and others) that Windows, Word and PDFsharp can't, so they convert, and removes PDF passwords. Source: https://pdfium.googlesource.com/pdfium, https://github.com/bblanchon/pdfium-binaries |
| Microsoft.Extensions.Logging.Abstractions, System.Security.Cryptography.Pkcs | 8.0.x | MIT, © .NET Foundation and Contributors | Dependencies of PDFsharp |
| SkiaSharp, SkiaSharp.NativeAssets.Win32 | 3.119.2 | MIT, © Microsoft Corporation | WebP output, reading WebP without Microsoft's WebP extension, and drawing SVGs. The native libSkiaSharp.dll contains Skia (BSD-3-Clause, © Google), libwebp (BSD-3-Clause, © Google) and the other libraries listed in https://github.com/mono/SkiaSharp/blob/main/THIRD-PARTY-NOTICES.txt. Source: https://github.com/mono/SkiaSharp |
| Svg.Skia, Svg.Model, Svg.SceneGraph, Svg.Animation, ShimSkiaSharp | 4.9.1 | MIT, © Wiesław Šoltés | Reading SVG drawings (SVG to PNG, JPG, WebP …). Source: https://github.com/wieslawsoltes/Svg.Skia |
| Svg.Custom | 4.9.1 | MS-PL (Microsoft Public License), © SVG.NET contributors | The SVG parser Svg.Skia builds on (a build of SVG.NET). Source: https://github.com/svg-net/SVG |
| Magick.NET (Magick.NET-Q8-x64, Magick.NET.Core) | 15.1.0 | Apache-2.0, © Dirk Lemstra; ImageMagick: ImageMagick License, © ImageMagick Studio LLC | Reads AVIF pictures with their transparency (Windows' reader drops it), HEIC/HEIF photos on PCs without Microsoft's paid HEVC extension, and DDS, TGA, PSD, EXR and the other formats in Convert › More. The native Magick.Native-Q8-x64.dll includes libheif (LGPL-3.0, © struktur AG) and libde265 (LGPL-3.0, © struktur AG), both living in that separate DLL, which can be replaced; dav1d (BSD-2-Clause, © VideoLAN and dav1d authors), libaom (BSD-2-Clause, © Alliance for Open Media) and the other libraries listed at https://github.com/dlemstra/Magick.NET. Source: https://github.com/dlemstra/Magick.NET |
| Concentus | 2.2.2 | BSD-3-Clause, © Logan Stromberg (a C# port of Opus, © Xiph.Org Foundation, Skype Limited, CSIRO and others) | Reads and writes Opus audio: voice notes (.ogg/.opus) and OGG output. Source: https://github.com/lostromb/concentus |
| Concentus.OggFile | 1.0.7 | MS-PL (Microsoft Public License), © Logan Stromberg | Reads and writes the Ogg container for Opus. Source: https://github.com/lostromb/concentus.oggfile |
| NVorbis | 0.10.5 | MIT, © Andrew Ward | Reads Vorbis .ogg audio. Source: https://github.com/NVorbis/NVorbis |
| IBM Plex Sans Arabic (4 weights, in `src/OrbitDrop.UI/Assets/Fonts`) | 1.101 | SIL Open Font License 1.1, © IBM Corp. (licence text in the same folder) | The Arabic interface. Source: https://github.com/IBM/plex |
| ZXing.Net | 0.16.10 | Apache-2.0, © ZXing.Net authors (port of ZXing, © ZXing authors) | Read QR code: finds QR codes in pictures, on this PC. Source: https://github.com/micjahn/ZXing.Net |
| Microsoft.Web.WebView2 | 1.0.4022.49 | BSD-3-Clause, © Microsoft Corporation | Save a link as PDF: opens the page with Windows' own web engine (WebView2 Runtime, part of Windows). Source: https://www.nuget.org/packages/Microsoft.Web.WebView2 |
| ExCSS | 4.3.1 | MIT, © Tyler Brinks | CSS inside SVG files |
| HarfBuzzSharp, HarfBuzzSharp.NativeAssets.Win32 | 8.3.1.3 | MIT, © Microsoft Corporation (HarfBuzz: MIT, © HarfBuzz contributors) | Text inside SVG files |

### In OrbitDropCdr.exe (the built-in CorelDRAW reader)

Compiled from these unmodified upstream source releases by `build/cdr/build-cdr.ps1`, which pins each archive's SHA-256. Their licence texts ship in the `licenses` folder next to OrbitDrop.

| Component | Version | Licence | Source |
|---|---|---|---|
| libcdr | 0.1.9 | MPL 2.0, © The Document Foundation and libcdr contributors | https://dev-www.libreoffice.org/src/libcdr/libcdr-0.1.9.tar.xz |
| librevenge | 0.0.6 | MPL 2.0 (dual-licensed MPL 2.0 / LGPL 2.1+; used under the MPL 2.0), © librevenge contributors | https://dev-www.libreoffice.org/src/librevenge-0.0.6.tar.bz2 |
| Little CMS (lcms2) | 2.16 | MIT, © Marti Maria Saguer | https://github.com/mm2/Little-CMS/releases/tag/lcms2.16 |
| zlib | 1.3.1 | zlib licence, © Jean-loup Gailly and Mark Adler | https://github.com/madler/zlib/releases/tag/v1.3.1 |
| Boost (header-only parts) | 1.86.0 | Boost Software License 1.0 | https://archives.boost.io/release/1.86.0/source/boost_1_86_0.tar.bz2 |

The MPL 2.0 covered files are used as published; their source code is available at the links above. The reader's own code is `src/OrbitDrop.CdrReader` in this repository (MIT). Text-encoding support comes from the copy of ICU built into Windows (not redistributed).

## Used from Windows, not redistributed

- **Windows Imaging Component (WIC):** image decoding and encoding.
- **Windows Media Foundation:** video and audio transcoding (H.264/AAC, WMV/WMA, MP3, WAV). Codecs come from Windows; HEVC, VP9 and similar depend on the Microsoft Store video extensions the user has installed.
- **Segoe UI Variable, Segoe Fluent Icons and Segoe MDL2 Assets fonts:** referenced by name and installed with Windows. OrbitDrop doesn't ship these fonts.
- **OLE drag-and-drop, Shell and DWM APIs:** documented Windows APIs.

## Development only (not shipped)

| Component | Licence |
|---|---|
| xUnit, xunit.runner.visualstudio | Apache-2.0 |
| Microsoft.NET.Test.Sdk | MIT |
| Inno Setup (installer compiler) | Inno Setup License (modified BSD-style) |

## Trademarks

CorelDRAW is a trademark of Corel Corporation (Alludo). Microsoft Word, Excel, PowerPoint and Windows are trademarks of Microsoft. Adobe, Illustrator and Photoshop are trademarks of Adobe. OrbitDrop is an independent project: it isn't affiliated with, sponsored or endorsed by any of them, and it mentions their file formats only to say which files it can open.

## Brand assets

The OrbitDrop icon is original work generated from vectors by `tools/IconGen` and covered by this repository's MIT licence. No assets from Tangerine or any other product are used.
