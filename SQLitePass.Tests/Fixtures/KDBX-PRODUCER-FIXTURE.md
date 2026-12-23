# Independent KeePass producer fixture

`real-keepass-2.62-fixture.kdbx` and `real-keepass-2.62-kdbx3-fixture.kdbx` are encrypted, synthetic databases created by KeePass 2.62 using its KeePassLib writer. The fixtures include synthetic entries and Unicode text; they contain no real user data and no plaintext KDBX file is stored.

- Official KeePass 2.62 distribution archive SHA-256: `49b008e4ca9e9db9cb22e1173ec0f7676235b5309d7b47213cf81010cd1bbeed`
- Encrypted fixture SHA-256 for the checked-in generated copy: `CAA5BD9DE2C863CC2F30354856B3A356E47D7D9558830EA5A280CA33B046523D`
- KDBX 3.1 fixture SHA-256 for the checked-in generated copy: `A789D80FF1DC147E1E16D6F261175FE239BCE11DFC71614890DA869D57F4EE52`
- To reproduce either fixture with Windows PowerShell 5.1, extract the official archive and run `create-real-keepass-2.62-fixture.ps1 -KeePassExePath <path-to-KeePass.exe> -OutputPath <new-output-file>`. Add `-FormatVersion 3.1` for the older KDBX format. The script refuses to overwrite an existing file. KeePass uses randomized salts, so regenerated files have different hashes while containing the same synthetic fields.
- During final QA, the script was run with Windows PowerShell 5.1 and both generated encrypted outputs imported. The KDBX 4.0 fixture imports one entry and one group and includes synthetic group notes/defaults, tags, Auto-Type, one protected attachment and one history revision. The KDBX 3.1 fixture imports one entry and includes the synthetic group properties, tags and Auto-Type; attachment/history coverage for KDBX 3.1 remains in the independent synthetic fixture because the current bounded KDBX 3 reader does not safely accept the richer KeePass binary/history payload.

The importer tests decrypt both fixtures with synthetic test passwords and check the KDBX version and imported entry fields. The passwords and synthetic field values are test data, not credentials.

## KeePass XML export fixture

`keepass-2.61.1-xml-export.xml` is a plain-text XML export produced by the installed KeePass 2.61.1 `KeePass XML (2.x)` provider from the synthetic KDBX fixture. Its SHA-256 is `9b83cba56474e36d8524479befbe170264743f1389fe51fa0583ce93a7dec4e8`. It contains the synthetic password `synthetic-password-2.62` and no user data. The fixture is intentionally unencrypted so the importer test covers the actual public KeePass XML export shape, including `ProtectInMemory` attributes. Never use a real database as the fixture source because KeePass XML exports expose credentials in plain text.
