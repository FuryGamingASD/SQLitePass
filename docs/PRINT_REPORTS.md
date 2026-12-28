# Print reports

SQLitePass exposes **File → Print report** and **File → Export report** in both desktop interfaces. Both commands read a complete authenticated snapshot, exclude Recycle Bin entries by default and offer three scopes:

- the entire active database;
- the selected group and its subgroups;
- the entries selected in the current result view.

The report can be tabular or detailed and lets the user choose group, title, user name, password, URL, notes, tags and last-modified fields. Passwords are never selected by default. Selecting the password field shows a clear-text warning and requires a second confirmation before the report is created. Export chooses TXT or HTML from the destination extension and uses the same fields, scope and warning.

The WPF interface opens the native Windows print dialog. The Avalonia interface previews the same Core-generated text and sends it to the Linux `lp` spooler without a shell; on Windows Avalonia uses the fixed operating-system `print` verb for the generated temporary text file. SQLitePass never accepts a user-supplied executable or command line.

Report data is rendered from an authenticated snapshot and the snapshot is cleared after the preview closes or the operation fails. The preview is read-only. A private temporary file is created only for the Avalonia spooler path and is deleted in `finally`; operating systems, printer drivers and receiving spoolers may retain their own copies of printed data.

TXT and HTML reports are intentionally not interchange formats. CSV, XML and KDBX exports retain their existing contracts and warnings.

## Limits and failure handling

The renderer projects selected fields, caps each field at 16,384 UTF-16 units, limits reports to 100,000 entries and 8,000,000 characters, and rejects cyclic or orphaned group hierarchies. Recycled descendants are excluded unless explicitly requested. HTML escaping and text output use the same bounded fields. Export refuses SQLite database destinations and checks cancellation before atomic replacement.

The Avalonia spooler path uses a private temporary file and removes it after submission, failure or cancellation. Linux cancellation stops the local lp client when possible. A job already accepted by the operating system may remain queued. Windows waits for the registered print handler to exit. The handler may delegate work to another process. Native printer and driver behavior requires physical verification. Automated tests use a controlled spooler and synthetic data.
