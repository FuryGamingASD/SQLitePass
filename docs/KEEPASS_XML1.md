# KeePass 1.x XML import and export

SQLitePass imports and exports the unencrypted KeePass 1.x XML exchange format from File in both desktop interfaces. Export is available as a separate command because the format is legacy and plaintext.

The importer accepts UTF-8 XML with a `pwlist` root and maps each `pwentry` to the standard SQLitePass fields: title, username, password, URL, notes, UUID, group path, creation/modification/access timestamps, expiry and standard icon ID. A `group` `tree` attribute becomes the parent path and the element text becomes the final group segment. Missing groups default to `General`.

The reader is bounded to the existing 32 MiB import limit, 100,000 entries, 32 XML levels and 1 MiB per mapped text field. DTDs, external entities, non-UTF-8 input, malformed UUIDs, invalid dates, invalid icon IDs and invalid group names are rejected. Imported values are staged and cleared if parsing fails.

The exporter writes UTF-8 XML with a `pwlist` root and one `pwentry` per active entry. It preserves title, username, password, URL, notes, group path, UUID, creation/modification/access timestamps, expiry and standard icon IDs. Group names, mapped text and XML characters are validated, the output is capped at 32 MiB, and the destination is replaced atomically through a private temporary file. The Recycle Bin is omitted.

KeePass 1.x does not provide the KeePass 2.x features used by SQLitePass's other XML flow. Custom fields, attachments, tags, Auto-Type rules and history are therefore not exported or imported. The source and exported XML contain credentials in plaintext; the UI shows a warning, and users should keep the file private and securely delete it after migration. The SQLite vault format and KeePass 2.x XML import/export contracts are unchanged.

Format details: [KeePass Import / Export](https://keepass.info/help/base/importexport.html).
