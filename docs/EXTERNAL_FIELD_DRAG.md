# Clipboard, external entry-field drag and capture protection

## Clipboard actions

WPF and Avalonia expose clipboard actions for title, username, password, URL and notes. Custom fields are available through a separate picker. The picker shows field names and a protected marker, never values. After one field is selected, SQLitePass loads only that value through an authenticated read with an entry revision and current group-ancestry check. A group moved into the Recycle Bin is rejected even when the entry revision did not change. The value is not added to the grid projection or saved to the vault by this action.

Password and custom-field copies use the existing clipboard coordinator and its configured timeout. The clipboard backend clears or restores text only while SQLitePass still owns the clipboard transfer. Windows refuses unsupported clipboard formats and unsafe leases. Linux X11/XWayland refuses known active clipboard managers and keeps its documented ownership checks. Clipboard history, synchronization and unknown consumers can retain text outside SQLitePass control. A protected marker describes the KeePass field's storage/interchange marker, not a guarantee that a managed .NET string is zeroed in memory. Disposal clears the temporary wrapper's reference, while immutable string memory and clipboard consumer copies remain subject to runtime and operating-system lifetime.

Time-based OTP copies expire at the earlier of the configured timeout and the code's remaining validity. HMAC-OTP copies use the configured timeout after the code is generated and the counter update is revision checked. OTP display and copy remain separate actions. Neither OTP type is part of the external field drag payload.

## External drag fields

SQLitePass supports dragging visible entry fields from the entry grid to another application on Windows and Linux desktop builds. The drag payload contains plain text for the selected field and retains the existing in-app entry identifier so dragging to a group still performs the existing move operation.

The supported fields are title, username, password, URL and notes. Passwords require an explicit temporary reveal before they can be placed in an external drag payload. WPF requires the password column to be revealed, while Avalonia requires the selected entry password preview to be revealed. A masked password is never exported as text. Custom fields and OTP values are available through copy actions and are not included in drag payloads.

The operating system and receiving application may retain a drag payload after SQLitePass releases it. Do not drag secrets to untrusted applications. SQLitePass does not write the payload to the vault, does not change the SQLite schema and does not launch a process or shell command. Locking or deactivating the application hides temporary password reveals according to the existing session policy.

## External receiver matrix

The applications below are proposed synthetic-text receivers. No receiver result is claimed until the native drag is performed and observed in the named session. Use disposable synthetic strings only and record the application version, toolkit, display session and whether the receiver inserted the exact string.

| OS and session | Receiver candidates | Fields to test | Current evidence |
| --- | --- | --- | --- |
| Windows 11 · WPF | Notepad and LibreOffice Writer | Title, username, URL, notes, and password after reveal | Not run in this lot |
| Windows 11 · Avalonia | Notepad and LibreOffice Writer | Title, username, URL, notes, and password after reveal | Not run in this lot |
| Linux · X11 | GNOME Text Editor (GTK) and Kate (Qt) | Title, username, URL, notes, and password after reveal | Not run in this lot |
| Linux · XWayland | GNOME Text Editor (GTK) and Kate (Qt), each confirmed as an XWayland client | Title, username, URL, notes, and password after reveal | Not run in this lot |
| Linux · native Wayland | GTK and Qt receivers | Drag, clipboard and OTP behavior | SQLitePass has no native Wayland drag/Auto-Type verification in this lot |

These are receiver candidates rather than a compatibility promise. Native Wayland behavior and interoperability with each receiving toolkit remain unverified.

## Screen-capture protection

On Windows, SQLitePass uses `SetWindowDisplayAffinity` with the supported exclusion flag and falls back to monitor-only affinity when needed. The native integration probe was extended to check the main vault window and settings dialog against the saved setting. The updated probe awaits the Windows CI run for lot C. It does not record a screenshot or prove that every screenshot, recording, remote-access or elevated capture path hides the contents. External capture output remains unverified.

No Linux capture-prevention backend is implemented. The current review found no corresponding application-level capture-exclusion entry in the documented Mutter `Meta.Window` API. GNOME's screen-cast path is exposed through a user-mediated portal for applications requesting capture, which does not provide SQLitePass with an opt-out for its own window ([Mutter API](https://gnome.pages.gitlab.gnome.org/mutter/meta/class.Window.html), [ScreenCast portal overview](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.ScreenCast.html)).

KDE Plasma 6.6 documents a user-configured window rule that excludes a window from screen recording. The KWin application-facing API documentation does not expose a client setter for this rule. This does not establish screenshot protection or an application-controlled backend, so SQLitePass does not claim Linux protection ([KDE Plasma 6.6 notes](https://blogs.kde.org/2026/02/21/this-week-in-plasma-6.6-is-here/), [KWin API](https://develop.kde.org/docs/plasma/kwin/api/)). The Weston content-protection protocol is a compositor-specific secure-output protocol intended for closed systems and DRM-style protection. It is not treated as a general GNOME/KDE screenshot-exclusion mechanism ([Weston content protection](https://wayland.app/protocols/weston-content-protection)).

Actual screenshot and recording checks on Windows, GNOME and KDE have not been performed in this lot. A future Linux backend needs an application-accessible compositor contract, verified capture output and explicit supported-version limits before it can be advertised.
