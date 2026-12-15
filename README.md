<p align="center"><img src="src/OrbitDrop.UI/Assets/orbitdrop-256.png" width="96" alt="OrbitDrop icon"></p>

<h1 align="center">OrbitDrop</h1>
<p align="center"><b>Your files. Your flow.</b><br>Convert, edit and manage files without opening an app. For Windows 10 (19041+) and 11.</p>

<p align="center"><a href="https://orbitdrop.essam.biz"><b>orbitdrop.essam.biz</b></a> · <a href="https://orbitdrop.essam.biz/features">Features</a> · <a href="https://orbitdrop.essam.biz/guides">Guides</a> · <a href="https://apps.microsoft.com/detail/9NJQRMQLL2SZ?cid=github">Microsoft Store</a></p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-hero-dark.gif">
    <img src="docs/guide/guide-hero.gif" width="600" alt="Dragging photo.png, tapping Shift, the OrbitDrop wheel opening, releasing on JPG and photo.jpg appearing next to the original">
  </picture>
</p>

## Download

<a href="https://apps.microsoft.com/detail/9NJQRMQLL2SZ?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" height="52" alt="Get it from Microsoft"></a>&nbsp;&nbsp;<a href="https://github.com/i3sam/OrbitDrop/releases/download/v1.0.5/OrbitDrop-Setup.exe"><img src="docs/design/download-installer.svg" height="52" alt="Download the installer"></a>

**The Microsoft Store is the easiest way:** it's free, installs without a security warning, and keeps OrbitDrop up to date.

<sub>The installer needs no admin rights or .NET. It isn't code-signed yet, so if Windows says "Windows protected your PC", click **More info → Run anyway**. Also available: [portable .zip](https://github.com/i3sam/OrbitDrop/releases/download/v1.0.5/OrbitDrop-Portable.zip) · [all releases](https://github.com/i3sam/OrbitDrop/releases)</sub>

This repository is the **free OrbitDrop**: everything in it is free and open source (MIT). The Microsoft Store version has the same free features and an optional paid Upgrade with extra tools, which isn't part of this repository.

## Screenshots

<table>
<tr><td><img src="docs/store/convert.png" alt="Convert any file in one drag"></td><td><img src="docs/store/shrink.png" alt="Shrink any file to any size"></td></tr>
<tr><td><img src="docs/store/keyboard.png" alt="No dragging? Press three keys"></td><td><img src="docs/store/modes.png" alt="Convert, Tools and Actions"></td></tr>
<tr><td><img src="docs/store/customize.png" alt="Make the wheel yours"></td><td><img src="docs/store/result.png" alt="Your original is never changed"></td></tr>
</table>

## How it works

**1. Drag a file, then tap Shift.** Start dragging one or more files in File Explorer or on the desktop and keep holding. Tap Shift once: the wheel opens around the pointer.

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-drag-dark.gif"><img src="docs/guide/guide-drag.gif" width="600" alt="Dragging a photo and tapping Shift opens the wheel"></picture>

**2. Let go on what you want.** The result appears **next to the original**, which is never changed. Let go on the centre or press **Esc** to cancel.

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-release-dark.gif"><img src="docs/guide/guide-release.gif" width="600" alt="Releasing on JPG creates photo.jpg next to photo.png"></picture>

**3. Tap Shift again for more.** Each tap switches between **Convert**, **Tools** and **Actions**.

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-modes-dark.gif"><img src="docs/guide/guide-modes.gif" width="600" alt="Tapping Shift cycles the wheel through Convert, Tools and Actions"></picture>

**Options with dots open into more choices.** Rest on one (like Compress) to see them; rest on the centre to go back, or let go straight away for the most common choice.

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-groups-dark.gif"><img src="docs/guide/guide-groups.gif" width="600" alt="Resting on Compress opens sizes; choosing 1 MB saves a compressed copy"></picture>

**No dragging?** Select files, press **Ctrl + Alt + Space** and click an option. Click the centre of the wheel (or tap Shift, or press the shortcut again) for **Tools** and **Actions**; **Esc** closes it.

**Or right-click.** Right-click files or folders in File Explorer and choose **OrbitDrop**. Copied a screenshot? Press **Ctrl + Alt + Space** with nothing selected and the wheel opens for the image. Every result can be **undone** for a few seconds (it goes to the Recycle Bin).

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-keyboard-dark.gif"><img src="docs/guide/guide-keyboard.gif" width="600" alt="With a file selected, Ctrl+Alt+Space opens the wheel and a click converts it"></picture>

**Make it yours.** Settings → **Wheel** shows your wheel: click a slice to hide it (click again to bring it back), drag a slice to move it, then **Save**.

<picture><source media="(prefers-color-scheme: dark)" srcset="docs/guide/guide-customize-dark.gif"><img src="docs/guide/guide-customize.gif" width="600" alt="In Settings, hiding BMP and TIFF and dragging PDF to the top, then Save, changes the real wheel to match"></picture>

The app includes the same guide with a hands-on practice step (tray menu → **How to use OrbitDrop**).

### What's in 1.0.5 (all free)

| Mode | Capabilities |
|---|---|
| Convert | **Images:** PNG, JPG, WebP, JFIF, BMP, TIFF, GIF, PDF, plus DDS, TGA, QOI and JPEG 2000 under **More**. Reads HEIC, AVIF, JPEG XL, Photoshop (PSD), SVG and camera RAW (HEIC and AVIF built in; JPEG XL and RAW when Windows has the codec) · **PDF:** pages to PNG or JPG, or to Word (DOCX) · **Video:** MP4, WMV, MKV in, animated GIF out, or the sound as MP3 / M4A / WAV / WMA / FLAC / OGG · **Audio:** MP3, M4A, WAV, WMA, FLAC, OGG and Opus voice notes · **Documents:** Word, Excel and PowerPoint to PDF (with Microsoft Office or LibreOffice installed) · **CorelDRAW:** CDR and CMX to PDF, SVG, PNG, JPG, WebP, TIFF, BMP (built in) · **Links:** a copied link or a .url file saved as a PDF of the whole page |
| Tools | **Images:** edit (crop, adjust, markup, redact), compress (by % or under 1 MB / 500 KB / 200 KB), resize (or an exact size), rotate & flip, grayscale, copy text (OCR), read a QR code, combine into one PDF · **PDF:** merge, split, compress (or under 1 MB … 50 KB), rotate pages · **Video:** trim, compress (720p / 1080p / 480p / half size), remove audio, snapshot, join · **Audio:** trim, compress, normalize, mono / stereo, find the BPM · **Archives:** extract ZIP, TAR, TAR.GZ, GZ · **Any file:** info and edit details, remove metadata or location |
| Actions | Show in folder, copy path or name, terminal, copy to / move to (recent and common folders), float (a shelf to drag files out later), share, set as wallpaper, zip, print, and **Who's using it?** (which app has a file locked). Works on folders too |

**More, outside the wheel:** paste a copied picture or text into File Explorer as a file (Ctrl + V) · **Text from the screen** (Ctrl + Alt + O, draw a box, copy or translate the words) · **Input lock** (one key locks the keyboard and mouse) · **Focus follows the mouse** · **Sleep in these apps** (OrbitDrop keeps out of games and apps that use the same keys) · settings sync through a folder, a code or a file · light, dark and glass looks · English, العربية, Português (Brasil), Deutsch, Español, Français and Ελληνικά.

**Private by design:** everything runs locally. No uploads, no account, no telemetry. The app only goes online for the update check against GitHub Releases (once a day) and when you ask it to (saving a link as a PDF, Translate). Updates install automatically when you are not using OrbitDrop, after their checksum is verified (Settings → About: turn either off any time).

## Need help?

- **Questions, or something not working:** [orbitdrop.essam.biz/feedback](https://orbitdrop.essam.biz/feedback). It goes straight to the developer, and you get a reply by email. In the app: tray menu → **Help & feedback**, or Settings → About → **Get help**.
- **Bugs and ideas in public:** [open an issue](https://github.com/i3sam/OrbitDrop/issues).

## Build from source

Requirements: Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). For the installer, add [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

```powershell
dotnet build OrbitDrop.slnx -c Release
dotnet test tests/OrbitDrop.Tests
dotnet run --project src/OrbitDrop.App          # runs from source (lives in the notification area)
./build/package.ps1                             # → artifacts/: setup.exe, portable.zip, SHA256SUMS.txt
```

More detail: [docs/development/building.md](docs/development/building.md).

## Repository map

| Path | What |
|---|---|
| `src/OrbitDrop.App` | Composition root, tray lifecycle, interaction controller |
| `src/OrbitDrop.UI` | Design system, radial wheel, toasts, Settings, onboarding |
| `src/OrbitDrop.Windows` | Win32/COM: drag detection, OLE drop target, tray, theme, shell |
| `src/OrbitDrop.Core` | Operation contracts, registry, collision-safe atomic output |
| `src/OrbitDrop.Conversion` / `Tools` | Operation providers (add capabilities here) |
| `src/OrbitDrop.Jobs` / `Infrastructure` | Background jobs, settings, local logs |
| `experiments/OrbitProbe` | Feasibility probe, kept as a regression and diagnostics tool |
| `docs/` | Research, architecture, design system, milestones |

## Documentation

**Status: 1.0.5.** The free app, as shipped in the Microsoft Store (without the paid Upgrade). The research behind the drag gesture is in [the feasibility report](docs/research/02-feasibility-report.md).

- [Initial assessment](docs/research/00-initial-assessment.md) · [Probe test sheet](docs/research/01-orbit-probe-test-sheet.md) · [Feasibility report](docs/research/02-feasibility-report.md)
- [Architecture & milestones](docs/architecture/03-architecture-and-milestones.md) · [Design system](docs/design/design-system.md) · [Milestone 1 summary](docs/milestones/M1-foundation.md)
- [Privacy policy](docs/PRIVACY.md): your files never leave your PC, and OrbitDrop collects no personal data.

## License

MIT. See [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). OrbitDrop is inspired by the interaction of Tangerine for Mac; it shares no code, artwork or branding with it.
