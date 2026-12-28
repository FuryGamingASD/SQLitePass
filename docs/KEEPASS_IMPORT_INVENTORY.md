# Inventario degli importatori KeePass

Riferimento [KeePass 2.62](https://keepass.info/download.html), sorgenti ufficiali `KeePass/DataExchange/Formats`, archivio SHA-256 `9C07B0539A013EE5E22B26FD806E472C1858BC2F3F7B3B4406F4404774263AC0`. La lista comprende i 61 provider con import abilitato, incluso Kaspersky che eredita il contratto Sticky Password. Il [catalogo ufficiale](https://keepass.info/help/base/importexport.html) documenta anche le procedure specifiche. CSV KeePass 1.x è esportazione nel provider ufficiale e dispone comunque di un import SQLitePass. KeePass HTML, Windows Favorites e XSL Transform sono provider di solo export.

| Provider KeePass | Percorso SQLitePass | Prova o fixture |
| --- | --- | --- |
| `AmpXml250` | `AlleMeinePassworteXml` | `AmpXml250.xml` |
| `AnyPwCsv144` | `AnyPasswordCsv` | `AnyPwCsv144.csv` |
| `BitwardenJson112` | `BitwardenJson` | `bitwarden-synthetic-export.json` |
| `ChromeCsv66` | `BrowserCsv` | `browser-synthetic.csv` |
| `CodeWalletTxt605` | `CodeWalletTxt` | `ImportAndSettingsTests` |
| `DashlaneCsv2` | `DashlaneCsv` | `dashlane-synthetic.csv` |
| `DashlaneJson6` | `DashlaneJson` | `DashlaneJson6.json` |
| `DataVaultCsv47` | `DataVaultCsv` | `DataVaultCsv47.csv` |
| `DesktopKnoxXml32` | `DesktopKnoxXml` | `DesktopKnoxXml32.xml` |
| `EnpassTxt5` | `EnpassTxt` | `EnpassTxt5.txt` |
| `FirefoxCsv143` | `BrowserCsv` | `browser-synthetic.csv` |
| `FlexWalletXml17` | `FlexWalletXml` | `FlexWalletXml17.xml` |
| `GenericCsv` | `GenericCsv` | `GenericCsvImportTests` |
| `HandySafeProXml12` | `HandySafeProXml` | `HandySafeProXml12.xml` |
| `HandySafeTxt512` | `HandySafeTxt` | `HandySafeTxt512.txt` |
| `KasperskyPwMgrTxt90` | `KasperskyPasswordTxt` | `KasperskyPwMgrTxt90.txt` |
| `KasperskyPwMgrXml50` | `KasperskyPasswordXml` | `KasperskyPwMgrXml50.xml` |
| `KeePassKdb1` | `KeePassKdb` | `KeePassKdb1.kdb` |
| `KeePassKdbx2` | `KdbxImportService` | `KdbxImportTests` |
| `KeePassKdbx2Repair` | `KdbxImportService.ReadRecoveryAsync` | `KdbxRecoveryTests` |
| `KeePassXXml041` | `KeePassXXml` | `KeePassXXml041.xml` |
| `KeePassXml1` | `KeePassXml1Import` | `keepass-1.x-synthetic-export.xml` |
| `KeePassXml2` | `KeePassXmlImport` | `KeePassXmlImportTests` |
| `KeeperJson16` | `KeeperJson` | `KeeperJson16.json` |
| `KeyFolderXml1` | `KeyFolderXml` | `KeyFolderXml1.xml` |
| `LastPassCsv2` | `LastPassCsv` | `lastpass-synthetic.csv` |
| `MSecureCsv355` | `MSecureCsv` | `MSecureCsv355.csv` |
| `MozillaBookmarksHtml100` | `MozillaBookmarksHtml` | `MozillaBookmarksHtml100.html` |
| `MozillaBookmarksJson100` | `MozillaBookmarksJson` | `mozilla-bookmarks-synthetic.json` |
| `NPasswordNpw102` | `NPasswordNpw` | `NPasswordNpw102.npw` |
| `NetworkPwMgrCsv4` | `NetworkPasswordCsv` | `NetworkPwMgrCsv4.csv` |
| `NortonIdSafeCsv2013` | `NortonIdentitySafeCsv` | `norton-identity-safe-synthetic.csv` |
| `OnePw1Pux8` | `OnePasswordPux` | `OnePw1Pux8.1pux` |
| `OnePwProCsv599` | `OnePasswordProCsv` | `OnePwProCsv599.csv` |
| `PVaultTxt14` | `PersonalVaultTxt` | `PVaultTxt14.txt` |
| `PassKeeper12` | `PassKeeperUi` | `WindowsSourceReader, AssistedImportTests` |
| `PinsTxt450` | `PinsTxt` | `PinsTxt450.txt` |
| `PpKeeperHtml270` | `PassphraseKeeperHtml` | `PpKeeperHtml270.html` |
| `PwAgentXml3` | `PasswordAgentXml` | `PwAgentXml3.xml` |
| `PwDepotXml26` | `PasswordDepotXml` | `PwDepotXml26.xml` |
| `PwExporterXml105` | `PasswordExporterXml` | `PwExporterXml105.xml` |
| `PwKeeperCsv70` | `PasswordKeeperCsv` | `PwKeeperCsv70.csv` |
| `PwMemory2008Xml104` | `PasswordMemoryXml` | `PwMemory2008Xml104.xml` |
| `PwPrompterDat12` | `PasswordPrompterDat` | `PwPrompterDat12.dat` |
| `PwSafeXml302` | `PasswordSafeXml` | `passwordsafe-synthetic.xml` |
| `PwSaverXml412` | `PasswordSaverXml` | `PwSaverXml412.xml` |
| `PwTresorXml100` | `PasswordTresorXml` | `PwTresorXml100.xml` |
| `PwsPlusCsv1007` | `PasswordsPlusCsv` | `PwsPlusCsv1007.csv` |
| `RevelationXml04` | `RevelationXml` | `RevelationXml04.xml` |
| `RoboFormHtml69` | `RoboFormHtml` | `RoboFormHtml69.html` |
| `SafeWalletXml3` | `SafeWalletXml` | `SafeWalletXml3.xml` |
| `SecurityTxt12` | `SecurityTxt` | `SecurityTxt12.txt` |
| `SplashIdCsv402` | `SplashIdCsv` | `SplashIdCsv402.csv` |
| `SteganosCsv20` | `SteganosCsv` | `SteganosCsv20.csv` |
| `SteganosUI2007` | `SteganosUi` | `WindowsSourceReader, AssistedImportTests` |
| `StickyPwXml50` | `StickyPasswordXml` | `StickyPwXml50.xml` |
| `TrueKeyCsv4` | `TrueKeyCsv` | `TrueKeyCsv4.csv` |
| `TurboPwsCsv5` | `TurboPasswordsCsv` | `TurboPwsCsv5.csv` |
| `VisKeeperTxt3` | `VisKeeperTxt` | `VisKeeperTxt3.txt` |
| `Whisper32Csv116` | `Whisper32Csv` | `Whisper32Csv116.csv` |
| `ZdnPwProTxt314` | `ZdnetPasswordProTxt` | `ZdnPwProTxt314.txt` |

## Verifiche e limiti

- Le 45 fixture di `SQLitePass.Tests/Fixtures/keepass-profiles/manifest.json` sono sintetiche. `KeePassImportProfileTests` verifica che il manifest copra ogni profilo esposto e controlla routing, campi e protezione degli extra. `scripts/Verify-KeePassImportProfiles.ps1` confronta tutti e 45 i profili con KeePass 2.61.1. Una seconda fixture KDB con metadati e allegato viene prodotta da KeePass e verificata separatamente. Gli altri percorsi nell’inventario hanno regressioni dedicate per KDBX, KDBX Repair, XML KeePass 1.x/2.x, CodeWallet, CSV/JSON aggiuntivi e le due UI assistite.
- I profili file usano limiti di 32 MiB, parser XML senza DTD, limiti di profondità e conteggio, JSON senza proprietà duplicate e ZIP senza percorsi pericolosi o duplicati. I campi personalizzati non mappati sono protetti. La scrittura avviene solo dopo conferma nella transazione di import esistente.
- KDB 1.x supporta AES e Twofish, password e file chiave, gruppi, date, icone, allegato e direttive Auto-Type validate. Impostazioni globali di nome utente e colore non sovrascrivono il vault di destinazione e vengono segnalate. Il test indipendente KDB generato da KeePass usa AES. Una conversione sintetica verificata con cifratura Twofish indipendente e KDF AES condivisa copre anche Twofish con password e file chiave.
- KDBX Repair usa solo il prefisso verificato e le voci XML complete. In KDBX 4 verifica HMAC di header e blocchi; in KDBX 3 verifica stream-start, hash dei blocchi e HeaderHash XML. Un header non valido, un primo blocco non verificabile o credenziali errate impediscono il recupero. Non ripara il file sorgente. Il recupero può omettere dati dopo il danno. Il percorso UI è disponibile in Avalonia dopo un errore di import; Core espone `ReadRecoveryAsync`.
- PassKeeper 1.2 e Steganos 2007 non forniscono un file di import. Su Windows l’utente seleziona la finestra, associa i campi per posizione, conferma la lettura e verifica ogni voce. La lettura UI Automation rifiuta campi protetti, finestre cambiate e associazioni duplicate. L’utente può mostrare il campo nella sorgente o inserirlo manualmente. Nessun tasto globale o appunto viene inviato alla sorgente. La navigazione tra voci è manuale e l’import finale è atomico. Linux non espone questi due comandi.
- Il verificatore nativo `dotnet run --project SQLitePass.WindowsImport.Verification -c Release --no-restore` usa una finestra sintetica separata e verifica lettura, rifiuto di campi protetti, duplicati e cambio finestra. Il controllo è passato il 29 dicembre 2026. PassKeeper e Steganos originali restano da verificare su Windows.

## Verifiche esterne pendenti

| Ambiente | Procedura | Risultato atteso |
| --- | --- | --- |
| Windows 10/11, PassKeeper 1.2 | Creare un archivio sintetico, aprire una voce, selezionare la finestra in SQLitePass, associare titolo/utente/password/note. Ripetere per due voci, annullare una seconda sessione e confrontare il vault. | Campi esatti, password protetta, nessuna scrittura su annullamento e sorgente invariata. Se UIA non espone i campi, documentare i controlli e verificare l’inserimento manuale. |
| Windows 10/11, Steganos Password Manager 2007 | Eseguire un backup SEF, usare solo un archivio sintetico con due gruppi e URL alternativo. Aprire ciascuna voce, associare i campi, verificare e importare. Confrontare sorgente e vault. | Gruppi, credenziali, note e primo URL disponibile corrispondono. Nessuna modifica alla sorgente. Ripristinare il backup solo se necessario e registrare versione e risultato. |
| Windows, KDB 1.x Twofish | Facoltativo controllo aggiuntivo con un produttore indipendente che supporti Twofish. | Gruppi, allegati e date corrispondono. Il test sintetico con password e file chiave è automatico. KeePass 2.61.1 non include il cifrario Twofish per l’export KDB. |

Comando oracle su Windows con KeePass installato `powershell -NoProfile -File scripts/Verify-KeePassImportProfiles.ps1 -KeePassExePath <percorso-KeePass.exe>`. Per rigenerare il KDB sintetico usare `scripts/New-SyntheticKeePassKdbFixture.ps1`. Non usare credenziali reali nei test.
