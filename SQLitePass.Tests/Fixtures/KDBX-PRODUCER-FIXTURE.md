# Independent KeePass producer fixture

## Disabled recycle-bin verification

Build the Debug interop verifier, then use its `create-export <new-vault> <new-kdbx> --disabled-recycle-bin` command with a synthetic password on stdin. Pass the resulting file as `-KeePassKdbxPath` to the real KeePass verification script below, with the same synthetic password, default title and tag, and `-RequireDisabledRecycleBin -RequireHistory -RequireAttachment`. KeePassLib checks that recycling is off, the bin UUID resolves to one collapsed group with one deleted entry, the tag survives and the effective search and Auto-Type permissions are both off. The Core reader also checks the recycle-bin list. This scenario passed with KeePass 2.61.1.0 on 27 December 2026.

`real-keepass-2.62-fixture.kdbx` and `real-keepass-2.62-kdbx3-fixture.kdbx` are encrypted, synthetic databases created by KeePass 2.62 using its KeePassLib writer. The fixtures include synthetic entries and Unicode text, protected OTP fields, a reference template, one KeePass `DeletedObject` tombstone, attachment and history data. They contain no real user data and no plaintext KDBX file is stored.

- Official KeePass 2.62 distribution archive SHA-256: `49b008e4ca9e9db9cb22e1173ec0f7676235b5309d7b47213cf81010cd1bbeed`
- KDBX 4.0 fixture SHA-256: `B77DE8F32998CE628C9B9C571F3F7149439E23A06121E438AA8539387AC20426`
- KDBX 3.1 fixture SHA-256: `B36BBCD41F72126D5069CE03CAAFD849EC73A8EF3269E7477FE1749CBC35D967`
- To reproduce either fixture with Windows PowerShell 5.1, extract the official archive and run `create-real-keepass-2.62-fixture.ps1 -KeePassExePath <path-to-KeePass.exe> -OutputPath <new-output-file>`. Add `-FormatVersion 3.1 -IncludeRichPayload` for the checked-in rich KDBX 3 fixture. The script refuses to overwrite an existing file. KeePass uses randomized salts, so regenerated files have different hashes while containing the same synthetic fields.
- During final QA, the script was run with Windows PowerShell 5.1 and both generated encrypted outputs imported. The KDBX 4.0 and KDBX 3.1 fixtures each import one entry and one group and include synthetic group notes/defaults, tags, Auto-Type, one protected attachment and one history revision. The bounded KDBX 3 reader decrypts protected metadata binaries before the protected entry strings; attachment/history data is still synthetic and contains no real credentials.

The importer tests decrypt both fixtures with synthetic test passwords and check the KDBX version and imported entry fields. The protected OTP secret is the RFC 6238 test vector `12345678901234567890` encoded as Base32. At Unix time 59, SQLitePass produces `287082`. The passwords and synthetic field values are test data, not credentials.

`rich-sqlitepass-kdbx41-fixture.kdbx` is a separate encrypted SQLitePass-generated KDBX 4.1 file fixture. It contains only synthetic data and is used to exercise the file-based import path with a password, tag, attachment, history revision and Recycle Bin entry. Its test password is `synthetic KDBX 4.1 fixture only`; the importer test first confirms that the encrypted bytes do not expose the password.

## Independent KDBX 4.1 fixture

KeePass 2.61.1.0 wrote `real-keepass-2.61.1-kdbx41-fixture.kdbx` from the checked-in KeePass 2.62 KDBX 4.0 file. Its SHA-256 is `181F468AB86ADEA61B2B941420AD41E05BE92373B21AB2EBF7FBB8C3CCB54E00`. The original synthetic title, OTP/reference fields, tombstone, attachment and history remain unchanged. With Windows PowerShell 5.1, run `create-keepass-kdbx41-fixture.ps1 -KeePassExePath <path-to-KeePass.exe> -OutputPath <new-file>`. The script checks the source hash, refuses to replace an existing file and verifies the 4.1 header. The new icon UUID and database salts vary across runs.

| Producer | KDBX | Group and icon coverage |
| --- | --- | --- |
| KeePass 2.62 | 3.1 and 4.0 | Unicode name and notes, open folder icon, expanded group, search and Auto-Type enabled, default sequence, protected OTP, reference template, attachment, history and tombstone |
| KeePass 2.61.1 | 4.1 | Same group settings with a collapsed group, a group tag and a named PNG referenced by both group and entry, plus the same protected OTP, reference, attachment, history and tombstone |

`ImportsRichKeePassProducerFixtureIntoAuthenticatedVault` checks each import plan and the authenticated snapshot of its new vault. It verifies the entry, protected password and OTP, attachment, history revision, tag, Auto-Type association, reference, group and tombstone. The KDBX 4.1 case checks its custom icon. The source bytes must stay unchanged. Debug and Release contain three profile cases for this test.

## Real KeePass boundary verification

`scripts/Verify-KeePassRealInterop.ps1` runs under Windows PowerShell 5.1 because the installed KeePass 2.x executable targets the .NET Framework. It opens a supplied KDBX through the real `KeePassLib`, validates the rich fields selected by the switches and invokes the net10 `SQLitePass.InteropVerifier` companion for Core import and reimport. `-RequireInteropPayload` checks protected OTP fields, the RFC test vector, the reference template, inherited group sequence and one `DeletedObject`. `-RequireCustomIcons` checks the entry and group references in the 4.1 fixture. When `-SQLitePassKdbxPath` is supplied, separate export title/tag options and `-RequireExportRecycleBin`/`-RequireExportTemplates` validate the SQLitePass-produced file. The companion reads passwords from standard input and emits structural results only. Build it first with `dotnet build SQLitePass.InteropVerifier/SQLitePass.InteropVerifier.csproj`.

For a checked-in producer fixture, run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Verify-KeePassRealInterop.ps1 `
  -KeePassExePath 'C:\Program Files\KeePass Password Safe 2\KeePass.exe' `
  -KeePassKdbxPath SQLitePass.Tests\Fixtures\real-keepass-2.62-fixture.kdbx `
  -KeePassPassword 'synthetic KeePass 2.62 fixture only' `
  -ExpectedTitle 'KeePass 2.62 Ω fixture' -ExpectedTag synthetic `
  -RequireAttachment -RequireHistory -ExpectedSourceHistoryBytes 1747 -RequireInteropPayload
```

KeePassLib 2.61.1.0 and 2.62.0.0 each read the three producer profiles and three SQLitePass export profiles. Core independently imported all producer fixtures and reimported the outputs. The six producer-reader combinations and six exporter-reader combinations passed. The checks include attachment and history, protected fields, OTP configuration, reference template, group sequence, tombstone, Recycle Bin, templates in the exports and the 4.1 icon. `PwEntry.GetSize()` reports 1,747 bytes for the synthetic historical revision in each producer fixture. The 4.1 producer fixture was derived from the KeePass 2.62 4.0 fixture by KeePass 2.61.1.0. These results are KeePassLib and Core evidence. The KeePass desktop GUI was not verified in this session and remains an external manual check.

The local run recorded KeePass `2.61.1.0`, one group, one attachment, one history revision and the expected Auto-Type/tag/protected-password contract. Passwords must remain synthetic and must never be committed or printed. This is a boundary audit for one installed version; it does not close the multi-version KeePass gate by itself.

## KeePass XML export fixture

`keepass-2.61.1-xml-export.xml` is a plain-text XML export produced by the installed KeePass 2.61.1 `KeePass XML (2.x)` provider from the synthetic KDBX fixture. Its SHA-256 is `9b83cba56474e36d8524479befbe170264743f1389fe51fa0583ce93a7dec4e8`. It contains the synthetic password `synthetic-password-2.62` and no user data. The fixture is intentionally unencrypted so the importer test covers the actual public KeePass XML export shape, including `ProtectInMemory` attributes. Never use a real database as the fixture source because KeePass XML exports expose credentials in plain text.
