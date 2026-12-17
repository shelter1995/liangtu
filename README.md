# Liangtu · screenshots on a clothesline for Windows

Hang screenshots at the top of your screen, copy or annotate them, drag them to another app, collect them in a basket, or pin them to your desktop.

Liangtu is a community Windows port of [Tendedero](https://github.com/alejandrobujan/tendedero) by Alejandro Buján. It uses its own name and icon and is not an official Tendedero Windows release. [简体中文](README.zh-CN.md)

## Download 0.10.7

> **Upgrading from 0.10.7 or earlier?** These packages were migrated unchanged. Their built-in updater still checks the old fork and cannot find new releases here. Download the new version manually from [this repository’s releases](https://github.com/shelter1995/liangtu/releases).

- [Windows x64 installer](https://github.com/shelter1995/liangtu/releases/download/windows-v0.10.7/Liangtu-0.10.7-Setup-x64-r1.exe), recommended for most users. Includes the .NET desktop runtime and installs for the current user.
- [Portable Windows x64 ZIP](https://github.com/shelter1995/liangtu/releases/download/windows-v0.10.7/Liangtu-0.10.7-Windows-x64-portable.zip). Extract the entire archive and run Start.cmd or Liangtu.exe.
- [Release notes and SHA-256 files](https://github.com/shelter1995/liangtu/releases/tag/windows-v0.10.7).

Targets Windows 10/11 x64, with validation focused on Windows 11. Builds are unsigned and Windows may show an unknown-publisher prompt. SHA-256 files verify integrity. No native ARM64 build is available.

## Upgrading

Save your edits first. Settings and inbox files stay in the same directory. For 0.8.2 or earlier, use option 3.

1. **Check online** (later builds that use this repository for updates). Open Windows updates and upgrades from the tray and check for updates. When you choose to download an update, Liangtu automatically selects `Setup-x64-r*.exe` for an installed copy or `portable.zip` for a portable copy.
2. **Import a local package**. In the same tray window, choose the import option and select the complete ZIP without extracting it. Use `Installer-r*.zip` for an installed copy or `portable.zip` for a portable copy. For both tray methods, choose to exit and update after verification.
3. **Upgrade manually**. Quit Liangtu from the tray. For an installed copy, run the new `Setup-x64-r*.exe`. For a portable copy, extract the entire new `portable.zip` into the existing program folder and overwrite the old files.

## Everyday controls

Move the pointer to the top edge, or press Ctrl+Alt+T, to show/hide the line. Ctrl+Alt+S captures a region. Both shortcuts can be changed or cleared. Win+Shift+S continues to use the Windows Snipping Tool; enable screenshot handling to receive its images and recordings. Images copied from other applications require the separate “Hang copied images” option, off by default.

Click a card to copy the original, double-click to open, hold the image to annotate, or drag to share. Hold the clip for 450ms to pin the image. Desktop pins support dragging and wheel zoom; Esc, close, or “Return to line” hangs the image back. The separate basket action stores it instead.

The basket provides history, search, multi-selection, preview, remounting, and saved copies. Taking down a card or exceeding the presentation capacity preserves its file. Only the explicit Recycle Bin command deletes files.

Image and video annotation share text, pen, highlighter, arrows, shapes, selection and transformations. Video adds trim and annotation time ranges. Saved annotations are flattened into pixels rather than stored as an editable project.

Seven themes cover the shelf and editing windows. Version 0.10.7 adds continuous frame transitions between the shelf and desktop pins, a separate toolbar fade, and faster gesture responses while retaining bounded-window handoffs that avoid full-screen shelf resizing.

The line normally avoids full-screen applications. Game do-not-disturb hides pins and suppresses automatic reveals and sounds while continuing collection; the display hotkey remains available for an explicit reveal. Measured capture origins take priority. Unmeasured third-party entries use the clipboard-event pointer as a placement heuristic, not a claim that every capture tool exposes its exact selection.

## Video and local data

The installer optionally downloads FFmpeg/FFprobe, with fallback sources, fixed SHA-256 verification, and an offline component ZIP option. Portable packages do not bundle FFmpeg; use a local installation or tools/ directory. Image features work without it. See the [video component instructions](https://github.com/shelter1995/liangtu/blob/main/installer/video-component-readme.txt).

Settings and inbox data are stored in `%LOCALAPPDATA%/Liangtu`. Screenshot processing is local, with no account, telemetry, or screenshot uploads. Update checks/downloads and video component installation require a connection. Uninstalling keeps data by default; removal must be chosen explicitly. Saving or trimming can replace the original file, so review the result before saving.

## Build from source

The Windows application is maintained at the root of this repository on the `main` branch. Build requirements: Windows x64, .NET 8 SDK, PowerShell 7, Visual C++ Build Tools, and the Windows SDK.

```powershell
git clone https://github.com/shelter1995/liangtu.git
cd liangtu
pwsh -File test-safe.ps1
pwsh -File build.ps1
```

`src/Liangtu` contains WPF and Windows integration; `src/Liangtu.Core` contains layout/gesture policy. Build and verification scripts are under `scripts`, with Inno Setup definitions under `installer`. Installer packaging requires Inno Setup in `.tools/InnoSetup`. The original Swift implementation is available in the upstream Tendedero repository.

The current revision passed 486 controlled regression checks and was approved after local use. This does not cover every graphics driver, remote session, Windows 10 installation, or physical mixed-DPI setup. See the [0.10.7 verification record](https://github.com/shelter1995/liangtu/blob/main/docs/verification-v0.10.7.md). Include the version, display scaling/layout, reproduction steps, and error text when reporting issues; review screenshots and logs for private content before sharing.

The original MIT license and name/icon exclusions are preserved. Packages include applicable .NET, FFmpeg and other notices. Liangtu uses independent branding and generated assets.

## Project origin and maintenance

Liangtu is maintained independently by [shelter1995](https://github.com/shelter1995) in this repository. Its original design and Windows port are based on [Tendedero](https://github.com/alejandrobujan/tendedero) by **Alejandro Buján**, using v1.6.0, commit `32a3e47187fdea7b2fd43b3ab5a913f0ed33724a`, as the source baseline. See [UPSTREAM.md](UPSTREAM.md) for attribution and migration history and [MAINTAINING.md](MAINTAINING.md) for the maintenance workflow.

The original copyright notice and [license](LICENSE) are retained. Tendedero’s name and icon are excluded from its code license; Liangtu uses its own branding. It is not an official release or an endorsement by the upstream author.
