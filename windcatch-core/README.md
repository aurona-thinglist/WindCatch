# WindCatch Core

A Rust source starter for a Windows video downloader. It uses three backends:

- Direct media URLs with common file extensions: `curl`.
- HLS `.m3u8` playlists: `ffmpeg` stream copy.
- Webpage URLs: `yt-dlp`, which supplies its own public site extractors.

## Build on Windows

Install Rust with rustup. Install `yt-dlp` for webpage extraction and FFmpeg for HLS (curl is available on current Windows versions or can be supplied separately). In PowerShell:

```powershell
cargo build --release
.\target\release\windcatch-core.exe --help
```

## Use

```powershell
.\target\release\windcatch-core.exe "https://example.org/video.mp4" -o video.mp4
.\target\release\windcatch-core.exe "https://example.org/master.m3u8" -o episode.mp4
.\target\release\windcatch-core.exe "https://video-site.example/watch/123" -o "%(title)s.%(ext)s"
```

Tool paths can be set with `--curl`, `--ffmpeg`, and `--yt-dlp`. The program refuses to overwrite an explicit existing output path. Ctrl+C interrupts the active helper process.

Webpage URLs are passed to yt-dlp's installed extractor set, so coverage depends on yt-dlp.
