# Test fixtures

| File | Source | Licence |
|---|---|---|
| `fdo65220-2.cdr` | LibreOffice's test suite: `writerperfect/qa/unit/data/draw/libcdr/pass/` in https://github.com/LibreOffice/core | MPL 2.0 |
| `prores.mp4`, `mjpeg.mp4`, `h264-10bit.mp4` | Generated for OrbitDrop's tests with FFmpeg's `testsrc2` pattern (1 s, 128 × 72): video formats Windows can't decode | Generated, no third-party content |

- `transparent-square.avif`: 256×256, an opaque red 128×128 square on a fully transparent background (made with ffmpeg/libaom from a PNG, alpha as an auxiliary image). 0.9.2: AVIF → PNG must keep the transparency.
- `voice-note.opus`: 3 s mono 440 Hz tone, Opus at 24 kbps (like a WhatsApp/Telegram voice note). 0.9.2: voice notes → MP3.
- `vorbis.ogg`: 2 s stereo 660 Hz tone, Vorbis. 0.9.2: OGG (Vorbis) → MP3.
- `film-dts-60fps.mkv`: 1 s, 1280 × 720 at 60 fps H.264 with DTS sound (FFmpeg testsrc2 + sine). 0.9.5: an MKV film whose sound Windows can't read, and an MKV whose size and frame rate Windows doesn't report.
- `anime-10bit.mkv`: 1 s, 320 × 180 10-bit H.264 with AAC (FFmpeg testsrc2 + sine). 0.9.5: an MKV picture Windows can't decode.
- `locked-aes256-no-password.pdf`, `locked-rc4-no-password.pdf`: one-page PDFs ("Owner only test") locked with AES-256 / RC4-128 and an owner password only, so they open without a password but forbid printing (made with PyMuPDF). 0.9.5: Windows' PDF engine can't open AES-256 at all.
- `locked-aes256-password-1234.pdf`: the same page, AES-256, needs the password `1234` to open. 0.9.5: a clear message instead of an empty one; Unlock.
