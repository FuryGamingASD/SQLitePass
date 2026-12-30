# CSV export for KeePass

SQLitePass writes a quoted, comma-separated UTF-8 file. The standard KeePass field names are used for the five entry fields. Their order is `Account`, `Login Name`, `Password`, `Web Site`, and `Comments`. KeePass documents these names for its five-field CSV profile and provides a configurable [Generic CSV Importer](https://keepass.info/help/kb/imp_csv.html) in KeePass 2.x. See the [official KeePass import/export help](https://keepass.info/help/base/importexport.html).

Every field is quoted. A quote inside a field is escaped as `\"` and a backslash is escaped as `\\`. Embedded line breaks remain line breaks inside a quoted field. The Core importer accepts both this KeePass escaping and the earlier SQLitePass CSV header aliases `Title`, `Username`, `URL`, and `Notes`.

The optional `Group` column contains the complete group path. The opt-in `SQLitePassCustomFields` column is a SQLitePass extension that carries bounded custom-field names, values, and protection markers. It may be ignored by other CSV importers. To produce the five standard columns, omit the Group column and leave the custom-field extension disabled while keeping URL and Notes enabled. The ordinary desktop defaults include Group and omit the extension.

CSV is plaintext and intended for migration. The desktop clients show a warning before export. The file writer stages output beside the destination, checks cancellation before publication, and atomically replaces an existing destination only after a successful flush. It refuses database and recovery-file destinations. The temporary file uses private permissions where the platform supports them. CSV does not preserve attachments or history.

## KeePass 2.x manual interoperability check

The installed KeePass GUI checks for versions 2.61.1 and 2.62 have not been observed in this environment. The following procedure uses only synthetic data and keeps the two versions separate.

1. Use a disposable interactive Windows profile or VM. Build the candidate at the commit being audited and open a newly created SQLitePass Format 2 vault. Add one synthetic entry inside a nested synthetic group. Use a synthetic title, username, password, URL, notes, and one custom field with its protection marker. Include commas, a quote, a backslash, and a multiline note in synthetic values.
2. Export two new files. For the standard-profile file, disable Group and keep URL and Notes enabled. Leave the custom-field extension disabled. For the extended file, enable Group and the SQLitePass custom-field extension. Keep the files in a private temporary directory.
3. In KeePass 2.61.1, use File → Import → Generic CSV Importer for each file. Select UTF-8, comma as separator, double quote as text qualifier, and enable the importer's option to interpret backslash as an escape character. Set the field layout to `Account`, `Login Name`, `Password`, `Web Site`, and `Comments`, then map them to Title, User Name, Password, URL, and Notes. Ignore the first row as the header. For the extended file, add the Group column as the group path and use `/` as the group delimiter. If the importer does not offer that field, record the limitation and verify the remaining fields without claiming group reconstruction.
4. Verify the standard fields, preserved quote, backslash, comma, and multiline note. For the extended file, record whether `SQLitePassCustomFields` is ignored or imported as one custom field. Do not claim that protection metadata is preserved by KeePass unless the product exposes and verifies it.
5. Repeat with KeePass 2.62 using new file copies. Record the exact KeePass version, SQLitePass commit, file SHA-256, import mapping, observed result, warnings, and date for each profile. Do not open personal vaults or attach raw files or credential-bearing logs.
6. Delete the synthetic exports, vault, and temporary profile after recording the results. Keep the catalog item partial until both version checks are observed and the documented completion criteria are met.

The standard-header and escaping regression tests establish the produced file structure and SQLitePass round-trip. They do not substitute for the installed KeePass GUI checks above.
