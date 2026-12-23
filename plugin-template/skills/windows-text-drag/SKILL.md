---
name: windows-text-drag
description: Help the user drag explicitly selected text into the Windows Antigravity composer without sending.
---
# Windows text drag
Auto-recovery observes candidate pointer drags entering Antigravity. It reads the selected source range locally only when the source exposes it and the gesture started inside that range. It checks the exact visible message input before and after the drop; unchanged draft plus verified focus permits one paste, preserving the clipboard where possible. No prompt is sent. No source text is logged or stored. Ordinary typing, accepted native drops, unknown selection/focus, and same-app drags are not intercepted. Turn off recovery in the tray menu. Ctrl+Alt+D and Ctrl+Alt+Shift+D still open the explicit drag card; TXT is a user-initiated fallback. Native Quote remains available inside Antigravity.
## Startup
Use the tray menu checked startup option to enable or disable current-user Windows login startup. It is disabled for new installations and never overwrites a different installation path.
