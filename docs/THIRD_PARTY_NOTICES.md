# Third-party components

SQLitePass is distributed under GPL-3.0. Runtime dependencies retain their own license and copyright notices. The project lock files pin the package versions.

| Component | Version | Declared license |
| --- | --- | --- |
| Avalonia desktop UI and Fluent theme | 12.2.2 | MIT |
| SkiaSharp and Windows/Linux native assets | 4.159.0 | MIT |
| ZXing.Net QR decoding | 0.16.11 | Apache-2.0 |
| MicroCom.Runtime | 0.11.7 | MIT |
| Tmds.DBus.Protocol | 0.95.2 | MIT |
| Microsoft.Win32.SystemEvents | 11.0.0 | MIT |
| Microsoft.Windows.SDK.NET.Ref runtime files (Windows only) | 10.0.26100.56 | Windows SDK terms ([redistributable files](https://learn.microsoft.com/en-us/legal/windows-sdk/redist#microsoftwindowssdknetref)) |
| DgNet.Keepass vendored source | 0.2.0 snapshot | MIT |
| KeePass quality estimator source | 2.62 | GPL-2.0-or-later, adapted source retains upstream notices |
| Mark Burnett popular password list | Top 10,000 list (2011) | CC BY-SA 3.0, shipped as a separate gzip data file |
| BouncyCastle.Cryptography | 2.7.0 | MIT |
| Konscious.Security.Cryptography.Argon2 | 1.3.1 | MIT |
| Konscious.Security.Cryptography.Blake2 | 1.1.1 | MIT |
| Microsoft.Data.Sqlite and Microsoft.Data.Sqlite.Core | 11.0.0 | MIT |
| SQLite engine | 3.53.4 | Public domain |
| SQLitePCLRaw bundle, configuration, core and provider | 3.0.5 | Apache-2.0 |
| Velopack | 1.2.161 | MIT |

This table lists principal dependencies. Each Windows or Linux package includes a NuGet runtime inventory in `THIRD_PARTY_LICENSES/dependency-metadata.json` with its notices, and the vendored KDBX license and source notice under `THIRD_PARTY_LICENSES/DgNet.Keepass/`. Build and test tool versions are recorded in their own lock files and tool manifest. [Avalonia license sources](CROSS_PLATFORM.md#package-license-sources) · [KDBX source notice](../SQLitePass.Kdbx/NOTICE.md) · [Repository license](../LICENSE) · [SQLite public domain notice](https://sqlite.org/copyright.html)

The historical WPF notices and package metadata are retained for the Windows 1.1.x line. [Historical license sources](licenses/LICENSE-SOURCES.md)

## KeePass password quality estimator

`SQLitePass.Core/Services/KeepassQuality/KeePassQualityEstimator.cs` is adapted from KeePass 2.62 and retains the original KeePass copyright and GPL-2.0-or-later notice. SQLitePass's modifications are marked in the source file. KeePass is [licensed under GPL version 2 or later](https://keepass.info/help/v2/license.html), and the source archive is listed by the [official KeePass 2.62 release page](https://sourceforge.net/projects/keepass/files/KeePass%202.x/2.62/).

`SQLitePass.Core/Resources/MostPopularPasswords.txt.gz` is the popular-password dataset used by KeePass. KeePass credits Mark Burnett for the list of 10,000 top passwords in its [acknowledgements](https://keepass.info/help/base/credits.html). Burnett's [original list page](https://xato.net/10-000-top-passwords-6d6380716fe0) identifies CC BY-SA 3.0 and requests attribution. The dataset is kept as a separate, unchanged file and distributed under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). Its SHA-256 is `54283F9614F5F6879891B0DB5FD16300289FEC45DF8C08108E36B56734E3682F`. The list is not embedded into the estimator source or relabeled as GPL-3.0.
