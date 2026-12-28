# Inventario degli importatori KeePass

Perimetro del lotto 8 della [scaletta](audit/KEEPASS_PHASES_1_3_PLAN.md). Riferimento indipendente [KeePass 2.62](https://keepass.info/download.html), sorgenti ufficiali `KeePass/DataExchange/Formats`, archivio SHA-256 `9C07B0539A013EE5E22B26FD806E472C1858BC2F3F7B3B4406F4404774263AC0`. Le classi interne di supporto non sono formati selezionabili. Il [catalogo ufficiale](https://keepass.info/help/base/importexport.html) documenta anche le limitazioni dei prodotti. Le fixture sono sintetiche e non contengono credenziali reali.

Per ogni formato occorrono mapping di campi e gruppi, conservazione protetta dei dati non rappresentati, limiti, rifiuto dei file ambigui e corrotti, annullamento prima della scrittura e confronto indipendente quando eseguibile. I percorsi esistenti sono verificati nella loro variante indicata. Una somiglianza di estensione non prova compatibilità.

| Provider KeePass 2.62 | Formato | Stato iniziale / percorso |
| --- | --- | --- |
| `AmpXml250` | Alle meine Passworte XML | Da verificare e implementare |
| `AnyPwCsv144` | Any Password CSV | Da verificare e implementare |
| `BitwardenJson112` | Bitwarden JSON | BitwardenJson |
| `ChromeCsv66` | Google Chrome Passwords CSV | BrowserCsv |
| `CodeWalletTxt605` | CodeWallet TXT | CodeWalletTxt |
| `DashlaneCsv2` | Dashlane CSV (< 6) | DashlaneCsv, variante moderna con intestazione |
| `DashlaneJson6` | Dashlane JSON (≥ 6) | Da verificare e implementare |
| `DataVaultCsv47` | DataVault CSV | Da verificare e implementare |
| `DesktopKnoxXml32` | DesktopKnox XML | Da verificare e implementare |
| `EnpassTxt5` | Enpass TXT | Da verificare e implementare |
| `FirefoxCsv143` | Mozilla Firefox Passwords CSV | BrowserCsv |
| `FlexWalletXml17` | FlexWallet XML | Da verificare e implementare |
| `GenericCsv` | CSV generico | GenericCsv |
| `HandySafeProXml12` | Handy Safe Pro XML | Da verificare e implementare |
| `HandySafeTxt512` | Handy Safe TXT | Da verificare e implementare |
| `KasperskyPwMgrTxt90` | Kaspersky Password Manager TXT | Da verificare e implementare |
| `KasperskyPwMgrXml50` | Kaspersky Password Manager XML | Da verificare e implementare |
| `KeePassCsv1` | KeePass CSV (1.x) | KeePassCsv |
| `KeePassHtml2` | KeePass HTML | Da verificare e implementare |
| `KeePassKdb1` | KeePass KDB (1.x) | KDB 1.x da implementare |
| `KeePassKdbx2` | KeePass KDBX (2.x) | KDBX 3.x/4.x |
| `KeePassKdbx2Repair` | KeePass KDBX (2.x) ( | riparazione KDBX non esposta |
| `KeePassXml1` | KeePass XML (1.x) | KeePassXml1 |
| `KeePassXml2` | KeePass XML (2.x) | KeePassXml |
| `KeePassXXml041` | KeePassX XML | Da verificare e implementare |
| `KeeperJson16` | Keeper JSON | Bitwarden/JSON non equivalente, da verificare |
| `KeyFolderXml1` | Key Folder XML | Da verificare e implementare |
| `LastPassCsv2` | LastPass CSV | LastPassCsv |
| `MozillaBookmarksHtml100` | Mozilla Bookmarks HTML | Da verificare e implementare |
| `MozillaBookmarksJson100` | Mozilla Bookmarks JSON | MozillaBookmarksJson |
| `MSecureCsv355` | mSecure CSV | Da verificare e implementare |
| `NetworkPwMgrCsv4` | Network Password Manager CSV | Da verificare e implementare |
| `NortonIdSafeCsv2013` | Norton Identity Safe CSV | NortonIdentitySafeCsv |
| `NPasswordNpw102` | nPassword NPW | Da verificare e implementare |
| `OnePw1Pux8` | 1Password 1PUX | Da verificare e implementare |
| `OnePwProCsv599` | 1PW & 1Password Pro CSV | OnePasswordProTsv solo variante TSV manuale |
| `PassKeeper12` | PassKeeper | Da verificare e implementare |
| `PinsTxt450` | PINs TXT | Da verificare e implementare |
| `PpKeeperHtml270` | Passphrase Keeper HTML | Da verificare e implementare |
| `PVaultTxt14` | Personal Vault TXT | Da verificare e implementare |
| `PwAgentXml3` | Password Agent XML | Da verificare e implementare |
| `PwDepotXml26` | Password Depot XML | Da verificare e implementare |
| `PwExporterXml105` | Password Exporter XML | Da verificare e implementare |
| `PwKeeperCsv70` | Password Keeper CSV | Da verificare e implementare |
| `PwMemory2008Xml104` | Password Memory 2008 XML | Da verificare e implementare |
| `PwPrompterDat12` | Password Prompter DAT | Da verificare e implementare |
| `PwSafeXml302` | Password Safe XML | PasswordSafeXml, variante Password Safe |
| `PwSaverXml412` | Password Saver XML | Da verificare e implementare |
| `PwsPlusCsv1007` | Passwords Plus CSV | Da verificare e implementare |
| `PwTresorXml100` | Passwort.Tresor XML | Da verificare e implementare |
| `RevelationXml04` | Revelation XML | Da verificare e implementare |
| `RoboFormHtml69` | RoboForm HTML (Logins/PassCards) | Da verificare e implementare |
| `SafeWalletXml3` | SafeWallet XML | Da verificare e implementare |
| `SecurityTxt12` | Security TXT | Da verificare e implementare |
| `SplashIdCsv402` | SplashID CSV | Da verificare e implementare |
| `SteganosCsv20` | Steganos Password Manager CSV | Da verificare e implementare |
| `SteganosUI2007` | Steganos Password Manager 2007 | Da verificare e implementare |
| `StickyPwXml50` | Sticky Password XML | Da verificare e implementare |
| `TrueKeyCsv4` | True Key CSV | Da verificare e implementare |
| `TurboPwsCsv5` | TurboPasswords CSV | Da verificare e implementare |
| `VisKeeperTxt3` | VisKeeper TXT | Da verificare e implementare |
| `Whisper32Csv116` | Whisper 32 CSV | Da verificare e implementare |
| `WinFavorites10` | Windows Favorites | Da verificare e implementare |
| `XslTransform2` | Trasformazione XSLT | Da verificare e implementare |
| `ZdnPwProTxt314` | ZDNet's Password Pro TXT | Da verificare e implementare |
