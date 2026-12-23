# Antigravity Text Drag for Windows

[简体中文](README.md) · MIT License · v1.1.2 · Windows x64

<img src="assets/icon.png" alt="Antigravity Text Drag" width="96" />

A lightweight, unofficial Windows tray companion that helps you move selected text into the Google Antigravity Desktop composer. It can attempt one guarded paste when an ordinary external text drop appears to have failed, without sending the prompt.

## Features

- **Guarded text-drop recovery:** drag an existing text selection toward the native composer. If the selected range is accessible and the draft appears unchanged, the helper attempts one paste after checking the destination and focus.
- **Text card:** Ctrl+Alt+D opens a draggable card from the current accessible text selection.
- **Clipboard fallback:** copy text yourself (Ctrl+C), then press Ctrl+Alt+Shift+D.
- **TXT fallback:** drag the TXT button on the card to create a UTF-8 file attachment.
- **Optional login startup:** toggle the checked startup option in the tray menu. Disabled by default for new installations.
- **Tray controls:** disable automatic recovery, use manual features, or exit.
- **Local diagnostics:** open a bounded drag-recovery log from the tray; it contains timestamps and fixed event codes only.
- No account, API key, telemetry service, client patch, CDP injection, or automatic message submission.

## Install

Download [AntigravityTextDrag.exe](bin/AntigravityTextDrag.exe) for Windows x64. Verify its SHA-256 against [SHA256SUMS.txt](SHA256SUMS.txt), then launch it. The tray icon may be under Windows notification overflow. This executable is unsigned; verify the file or build from source rather than disabling security protections.

For optional official Antigravity Sidecar lifecycle integration, download and extract the entire repository, install the official `agy` CLI, exit the standalone helper, and run `.\Install-Sidecar.ps1` in PowerShell. The installer uses a per-user location and refuses to overwrite an existing same-named plugin or installation directory. See the [official Sidecars documentation](https://antigravity.google/docs/sidecars/).

## Usage

First select some non-sensitive external text, then drag the existing selection onto Antigravity's composer. Check the resulting draft yourself before sending. If the source application cannot expose an accessible selection, use the explicit text card or clipboard shortcut. If automatic recovery cannot be verified, the helper retains a text card or shows a prompt where possible. Check the draft before using copy/paste or TXT. The text card remains available after a native text drop whose insertion cannot be verified.

## Optional Windows login startup

Place the executable in a durable directory first. Right-click the tray icon and toggle the startup option. This manages only the app's own current-user Run value, does not elevate or modify other startup entries, and refuses to overwrite a matching name that points to another installation. Windows Startup Apps may separately disable an entry. Turn it off before moving or uninstalling the executable. A single-instance mutex prevents duplicate helpers if Sidecar also launches it.

## Implementation

The companion is built using C# WinForms and Windows UI Automation. It uses a 20 ms pointer timer; it reads only the candidate selected range once a qualifying drag reaches Antigravity. It keeps pending capture results after mouse-up and uses the full UI Automation TextPattern document to compare drafts. Only a selection and baseline captured before release, an unchanged draft and verified focus permit one native paste; results arriving too late are for manual fallback only. It makes a best effort to restore the prior clipboard. It never presses Enter. Uncertain conditions result in a skip, a manual card or a notice rather than automatic retry.

## Privacy and limitations

The bounded local log `%LOCALAPPDATA%\AntigravityTextDrag\DropRecovery.log` records UTC timestamps and fixed event codes only and resets after approximately 64 KiB. It contains no selected text, draft, clipboard contents, window title or file path, and is not uploaded automatically. Normal selected text is processed locally in memory. Explicit TXT export writes files under `%LOCALAPPDATA%\AntigravityTextDrag\Attachments`; users can remove them when no longer needed. Temporary clipboard use may interact with Windows clipboard history. Password fields are skipped. Do not use sensitive text for initial testing.

Earlier versions were tested with synthetic text on Windows x64 and Antigravity Desktop 2.43.0, including Chinese, multiline text, emoji, and appending to a test draft. Other applications, versions, custom install paths, very fast gestures, and Windows architectures are not guaranteed. Text size is capped at 262,144 characters. The default target executable is under `%LOCALAPPDATA%\Programs\antigravity`.

**Experimental:** version 1.1.2 compares full UI Automation TextPattern documents, but accessibility providers may still be incomplete, unavailable or slow, and very fast drops can be missed. Recovery cannot be guaranteed to identify every success or failure correctly. Disable automatic recovery for important unsaved drafts and use manual copy instead.

## Build

Run `.\Build.ps1` on Windows with .NET Framework 4.x and its C# compiler. It builds the C# files in `src/` to `build/AntigravityTextDrag.exe` and runs the internal self-test. Version 1.1.2 builds on v1.1.1 with improved late-capture handling, guarded manual fallback, and bounded diagnostic logging. Its internal regression tests cover the late-capture and fallback decision checks; the sporadic reported failure has no stable reproduction yet.

Please report problems in GitHub Issues with versions, reproducible steps, relevant event codes from the tray diagnostic log and redacted screenshots. Do not share private chat content, paths, credentials, or clipboard contents.

## License

MIT. Unofficial independent project; not affiliated with or endorsed by Google. Google Antigravity names and marks belong to their respective owners.
