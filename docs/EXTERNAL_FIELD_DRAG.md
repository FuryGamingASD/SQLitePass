# External entry-field drag-and-drop

SQLitePass supports dragging visible entry fields from the entry grid to another application on Windows and Linux desktop builds. The drag payload contains plain text for the selected field and retains the existing in-app entry identifier so dragging to a group still performs the existing move operation.

Supported fields are title, user name, URL and notes. Passwords require an explicit temporary reveal before they can be placed in an external drag payload: WPF requires the password column to be revealed, while Avalonia requires the selected entry password preview to be revealed. A masked password is never exported as text.

The operating system and receiving application may retain a drag payload after SQLitePass releases it. Do not drag secrets to untrusted applications. SQLitePass does not write the payload to the vault, does not change the SQLite schema and does not launch a process or shell command. Locking or deactivating the application hides temporary password reveals according to the existing session policy.

The feature currently uses the native WPF/Avalonia drag transports. Native Wayland behavior and interoperability with every receiving toolkit remain part of the broader desktop verification work.
