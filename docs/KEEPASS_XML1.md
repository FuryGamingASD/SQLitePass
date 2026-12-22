# KeePass 1.x XML import

SQLitePass imports the unencrypted KeePass 1.x XML exchange format from File → Import in both desktop interfaces.

The importer accepts UTF-8 XML with a `pwlist` root and maps each `pwentry` to the standard SQLitePass fields: title, username, password, URL, notes, UUID, group path, creation/modification/access timestamps, expiry and standard icon ID. A `group` `tree` attribute becomes the parent path and the element text becomes the final group segment. Missing groups default to `General`.

The reader is bounded to the existing 32 MiB import limit, 100,000 entries, 32 XML levels and 1 MiB per mapped text field. DTDs, external entities, non-UTF-8 input, malformed UUIDs, invalid dates, invalid icon IDs and invalid group names are rejected. Imported values are staged and cleared if parsing fails.

KeePass 1.x does not provide the KeePass 2.x XML features used by SQLitePass's other XML flow. Custom fields, attachments, Auto-Type rules and history are therefore not imported. The source XML contains credentials in plaintext; keep it private and securely delete it after migration. The SQLite vault format and KeePass 2.x XML import/export contracts are unchanged.

Format details: [KeePass Import / Export](https://keepass.info/help/base/importexport.html).
