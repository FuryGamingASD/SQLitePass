# Print reports

SQLitePass exposes **File → Print report** in both desktop interfaces. The command reads a complete authenticated snapshot, excludes Recycle Bin entries by default and offers three scopes:

- the entire active database;
- the selected group and its subgroups;
- the entries selected in the current result view.

The report can be tabular or detailed and lets the user choose group, title, user name, password, URL, notes, tags and last-modified fields. Passwords are never selected by default. Selecting the password field shows a clear-text warning and requires a second confirmation before the report is created.

The WPF interface opens the native Windows print dialog. The Avalonia interface previews the same Core-generated text and sends it to the Linux `lp` spooler without a shell; on Windows Avalonia uses the fixed operating-system `print` verb for the generated temporary text file. SQLitePass never accepts a user-supplied executable or command line.

Report data is rendered from an authenticated snapshot and the snapshot is cleared after the preview closes or the operation fails. The preview is read-only. A private temporary file is created only for the Avalonia spooler path and is deleted in `finally`; operating systems, printer drivers and receiving spoolers may retain their own copies of printed data.

The report is intentionally not an interchange format. CSV, XML and KDBX exports retain their existing contracts and warnings.
