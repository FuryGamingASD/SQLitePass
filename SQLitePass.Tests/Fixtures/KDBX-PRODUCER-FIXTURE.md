# Independent KeePass producer fixture

## Disabled recycle-bin verification

Build the Debug interop verifier, then use its `create-export <new-vault> <new-kdbx> --disabled-recycle-bin` command with a synthetic password on stdin. Pass the resulting file as `-KeePassKdbxPath` to the real KeePass verification script below, with the same synthetic password, default title and tag, and `-RequireDisabledRecycleBin -RequireHistory -RequireAttachment`. KeePassLib checks that recycling is off, the bin UUID resolves to one collapsed group with one deleted entry, the tag survives and the effective search and Auto-Type permissions are both off. The Core reader also checks the recycle-bin list. This scenario passed with KeePass 2.61.1.0 on 27 December 2026.

`real-keepass-2.62-fixture.kdbx` and `real-keepass-2.62-kdbx3-fixture.kdbx` are encrypted, synthetic databases created by KeePass 2.62 using its KeePassLib writer. The fixtures include synthetic entries and Unicode text; they contain no real user data and no plaintext KDBX file is stored.

- Official KeePass 2.62 distribution archive SHA-256: `49b008e4ca9e9db9cb22e1173ec0f7676235b5309d7b47213cf81010cd1bbeed`
- Encrypted fixture SHA-256 for the checked-in generated copy: `CAA5BD9DE2C863CC2F30354856B3A356E47D7D9558830EA5A280CA33B046523D`
- KDBX 3.1 fixture SHA-256 for the checked-in generated copy: `0D339EAE97747EFAD66A0731A79DD40B168135826C0EF9195A0164F401F9979B`
- To reproduce either fixture with Windows PowerShell 5.1, extract the official archive and run `create-real-keepass-2.62-fixture.ps1 -KeePassExePath <path-to-KeePass.exe> -OutputPath <new-output-file>`. Add `-FormatVersion 3.1 -IncludeRichPayload` for the checked-in rich KDBX 3 fixture. The script refuses to overwrite an existing file. KeePass uses randomized salts, so regenerated files have different hashes while containing the same synthetic fields.
- During final QA, the script was run with Windows PowerShell 5.1 and both generated encrypted outputs imported. The KDBX 4.0 and KDBX 3.1 fixtures each import one entry and one group and include synthetic group notes/defaults, tags, Auto-Type, one protected attachment and one history revision. The bounded KDBX 3 reader decrypts protected metadata binaries before the protected entry strings; attachment/history data is still synthetic and contains no real credentials.

The importer tests decrypt both fixtures with synthetic test passwords and check the KDBX version and imported entry fields. The passwords and synthetic field values are test data, not credentials.

`rich-sqlitepass-kdbx41-fixture.kdbx` is a separate encrypted SQLitePass-generated KDBX 4.1 file fixture. It contains only synthetic data and is used to exercise the file-based import path with a password, tag, attachment, history revision and Recycle Bin entry. Its test password is `synthetic KDBX 4.1 fixture only`; the importer test first confirms that the encrypted bytes do not expose the password.

## Independent KDBX 4.1 fixture

KeePass 2.61.1.0 wrote `real-keepass-2.61.1-kdbx41-fixture.kdbx` from the checked-in KeePass 2.62 KDBX 4.0 file. Its SHA-256 is `37B0EEDC7CF2BCEC37AB6BE9ED631144701E6DCF41908F5B4683D37E0F6DAA70`. The original synthetic title and test password remain unchanged. With Windows PowerShell 5.1, run `create-keepass-kdbx41-fixture.ps1 -KeePassExePath <path-to-KeePass.exe> -OutputPath <new-file>`. The script checks the source hash, refuses to replace an existing file and verifies the 4.1 header. The new icon UUID and database salts vary across runs.

| Producer | KDBX | Group and icon coverage |
| --- | --- | --- |
| KeePass 2.62 | 3.1 and 4.0 | Unicode name and notes, open folder icon, expanded group, search and Auto-Type enabled, default sequence |
| KeePass 2.61.1 | 4.1 | Same group settings with a collapsed group, a group tag and a named PNG referenced by both group and entry |

`ImportsRichKeePassProducerFixtureIntoAuthenticatedVault` checks each import plan and the authenticated snapshot of its new vault. It verifies the entry, protected password and attachment, history revision, tag, Auto-Type association and parent group. The source bytes must stay unchanged. On 27 December 2026, `Verify-KeePassRealInterop.ps1` also opened all three files through KeePass 2.61.1.0 and the Core verifier using the options below with each source path.

## Real KeePass boundary verification

`scripts/Verify-KeePassRealInterop.ps1` runs under Windows PowerShell 5.1 because the installed KeePass 2.x executable targets the .NET Framework. It opens a supplied KDBX through the real `KeePassLib`, validates the rich fields selected by the switches, and invokes the net10 `SQLitePass.InteropVerifier` companion for the reverse import path. The companion reads the KDBX password from standard input and emits only structural results. Build it first with `dotnet build SQLitePass.InteropVerifier/SQLitePass.InteropVerifier.csproj`.

For a checked-in producer fixture, run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\Verify-KeePassRealInterop.ps1 `
  -KeePassExePath 'C:\Program Files\KeePass Password Safe 2\KeePass.exe' `
  -KeePassKdbxPath SQLitePass.Tests\Fixtures\real-keepass-2.62-fixture.kdbx `
  -KeePassPassword 'synthetic KeePass 2.62 fixture only' `
  -ExpectedTitle 'KeePass 2.62 Ω fixture' -ExpectedTag synthetic `
  -RequireAttachment -RequireHistory -ExpectedSourceHistoryBytes 1225
```

On 27 December 2026, KeePassLib 2.61.1.0 reported exactly 1,225 bytes for the single historical entry in each independent KDBX 3.1, 4.0 and 4.1 file. The optional switch checks the source with `PwEntry.GetSize()`. The test `ImportsRichKeePassProducerFixtureIntoAuthenticatedVault` checks the same value in the import plan and after authenticated storage. Use this expectation only on those three files.

The local run recorded KeePass `2.61.1.0`, one group, one attachment, one history revision and the expected Auto-Type/tag/protected-password contract. Passwords must remain synthetic and must never be committed or printed. This is a boundary audit for one installed version; it does not close the multi-version KeePass gate by itself.

## KeePass XML export fixture

`keepass-2.61.1-xml-export.xml` is a plain-text XML export produced by the installed KeePass 2.61.1 `KeePass XML (2.x)` provider from the synthetic KDBX fixture. Its SHA-256 is `9b83cba56474e36d8524479befbe170264743f1389fe51fa0583ce93a7dec4e8`. It contains the synthetic password `synthetic-password-2.62` and no user data. The fixture is intentionally unencrypted so the importer test covers the actual public KeePass XML export shape, including `ProtectInMemory` attributes. Never use a real database as the fixture source because KeePass XML exports expose credentials in plain text.
