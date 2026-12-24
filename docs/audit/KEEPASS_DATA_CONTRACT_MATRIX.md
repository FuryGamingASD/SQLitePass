# Matrice dei contratti dati KeePass

Questa matrice è il contratto esplicito tra i modelli SQLitePass e gli oggetti KDBX. `Conservato` significa che il campo viene importato ed esportato nel percorso supportato; `Conservato con limiti` identifica un limite documentato e verificato; `Perdita controllata` significa che il valore non viene copiato, viene conteggiato nel report e non viene scartato in silenzio.

Le prove automatiche principali sono `KdbxImportTests` e `KdbxExportTests`. Le fixture sintetiche non contengono credenziali reali: usano valori con prefisso `synthetic-` e destinazioni `.invalid`.

## `PwEntry` ↔ KDBX `Entry`

| Campo SQLitePass | Campo KDBX | Stato | Perdita/limite | Evidenza |
| --- | --- | --- | --- | --- |
| `Id`, `GroupId` | `Uuid`, gruppo padre | Conservato con limiti | UUID e gerarchia sono conservati nel formato supportato; il report segnala gli UUID KeePass non rappresentati dal formato SQLitePass. | Import/export KDBX |
| `Title`, `UserName`, `Password`, `Url`, `Notes`, `StandardFieldProtection` | Stringhe standard `Title`, `UserName`, `Password`, `URL`, `Notes` e flag `Protected`/`ProtectInMemory` | Conservato con limiti | KDBX usa il flag `Protected`; XML KeePass usa `ProtectInMemory` per voce. Il flag opzionale conserva la protezione per ciascun campo standard; i vault Format 2/XML precedenti usano il comportamento legacy (solo password protetta in export) quando il flag per-entry è assente. | `KdbxImportTests`, `KdbxExportTests`, `KeePassXmlExportTests`, `KeePassXmlImportTests` |
| `OverrideUrl` | `OverrideUrl` | Conservato | Viene validato come override URL; destinazioni non HTTP/HTTPS sono rifiutate dal servizio URL. | `KdbxExportTests`, `EntryUrlServiceTests` |
| `Tags`, `IconIndex`, `CustomIconUuid` | tag, `IconId`, UUID icona | Conservato con limiti | Le icone custom sono bounded e cifrate nel vault; dati corrotti o fuori limite producono fallback/report. | `CustomIconPresentationTests`, `KdbxImportTests` |
| `ForegroundColor`, `BackgroundColor` | colori alternati dell’entry | Conservato con limiti | Sono ammessi solo colori vuoti o `#RRGGBB`; valori malformati vengono rifiutati come input KDBX e non entrano nel payload. | `KdbxImportTests`, `KdbxExportTests` |
| `ExpiryDate`, `CreatedAt`, `UpdatedAt`, `LastAccessAt`, `UsageCount`, `LocationChangedAt` | `Times` | Conservato con limiti | Il contatore d’uso e la data di spostamento sono conservati per l’interchange KDBX; SQLitePass non li incrementa implicitamente. I valori negativi del contatore sono rifiutati come input invalido. | `KdbxImportTests`, `KdbxExportTests` |
| `CustomFields` | stringhe custom | Conservato con limiti | La protezione per campo viene mantenuta; la cifratura nativa SQLitePass resta indipendente dai flag KeePass. | `KdbxImportTests`, `KeePassXmlImportTests` |
| `Attachments` | `Binaries` | Conservato con limiti | Nome, bytes e flag KeePass `IsProtected` sono conservati nel KDBX 3/4 binary pool; le date proprie del binary non sono proprietà del boundary supportato e i limiti di dimensione restano applicati. Il vault SQLitePass è cifrato indipendentemente dal flag KDBX. | `AttachmentFileTests`, `KdbxImportTests`, `KdbxExportTests` |
| `AutoTypeEnabled`, `AutoTypeSequence`, opzioni, associazioni | `AutoType` | Conservato con limiti | Le associazioni oltre il limite e la sintassi non supportata vengono disabilitate o riportate; i riferimenti KeePass `{REF:...}` supportati restano nei campi e vengono risolti nello snapshot autenticato durante Auto-Type. | `AutoTypeAssociationStorageTests`, `KdbxImportTests` |
| `History` | `History` | Conservato con limiti | La retention del vault e il limite di 50 elementi/32 MiB sono applicati con report per ciò che viene rimosso. | `ReportsHistoryRemovedBySourceRetentionPolicy`, `KdbxExportTests` |

## `PwGroup` ↔ KDBX `Group`

| Campo SQLitePass | Campo KDBX | Stato | Perdita/limite | Evidenza |
| --- | --- | --- | --- | --- |
| `Id`, `ParentId`, `Name`, `SortOrder`, `CreatedAt`, `UpdatedAt`, `LastAccessAt`, `ExpiryDate`, `UsageCount`, `LocationChangedAt`, `IconIndex`, `IsExpanded` | UUID, parent, nome, ordine gerarchico, `Times`, `IconId`/XML `Icon`, stato espanso | Conservato con limiti | I gruppi vuoti, l’ordine dei fratelli, le date di creazione/modifica/accesso/scadenza/spostamento, il contatore d’uso, l’indice icona bounded 0–68 e lo stato espanso sono conservati quando il gruppo viene creato durante l’import; le date del gruppo radice KDBX vengono applicate al nuovo vault; l’import XML trasferisce i campi ai gruppi creati e mantiene `IsExpanded` anche con valore assente di default. Gli ordini negativi e i contatori negativi vengono rifiutati; le proprietà di un gruppo già esistente nella destinazione non vengono sovrascritte silenziosamente. | `ImportsKdbxWithOnlyEmptyGroupsIntoNewVault`, `KdbxImportTests`, `KdbxExportTests`, `KeePassXmlImportTests`, `KeePassXmlExportTests` |
| `Notes` | note gruppo | Conservato | Le note sono cifrate nel vault SQLitePass e passano nei formati supportati. | `KdbxImportTests`, `KeePassXmlImportTests` |
| `Tags` | `Tags` gruppo (KDBX 4.1) | Conservato con limiti | I tag sono testo delimitato bounded nel payload cifrato; gli editor singoli e batch li validano prima del salvataggio revision-checked. KDBX 3.x non li supporta e l’export rifiuta la perdita. Il filtro esatto eredita i tag dai gruppi antenati. | `VaultSecurityTests`, `AvaloniaHistoryMaintenanceTests`, `AvaloniaVaultTests`, `KdbxImportTests`, `KdbxExportTests`, `KeePassXmlExportTests`, `VaultFilterTests` |
| `IconIndex`, `CustomIconUuid` | `IconId`/XML `Icon` o `IconID`, UUID icona | Conservato con limiti | Gli indici standard sono bounded 0–68 in import/export KDBX/XML; indici o bytes custom fuori policy producono report/fallback e l’icona custom è validata prima del rendering. | `CustomIconPresentationTests`, `KeePassXmlImportTests`, `KeePassXmlExportTests` |
| `DefaultAutoTypeSequence`, `EnableAutoType`, `EnableSearching` | default e regole gruppo | Conservato | L’ereditarietà viene risolta nello snapshot autenticato e verificata anche in export. | `AutoTypeAssociationStorageTests`, `KdbxExportTests` |
| `IsRoot`, `IsRecycleBin`, `IsEntryTemplatesGroup` | metadata KeePass e gruppi speciali | Conservato con limiti | Gli elementi cancellati non sono riattivati come voci normali; gruppi vuoti e cestino sono trattati esplicitamente. | import/export KDBX |

## `VaultMetadata` ↔ KDBX metadata

| Campo SQLitePass | Campo KDBX | Stato | Perdita/limite | Evidenza |
| --- | --- | --- | --- | --- |
| `VaultName`, `Description`, `DefaultUserName`, `KeePassMemoryProtection`, `KeePassGenerator`, `KeePassMaintenanceHistoryDays`, `KeePassDatabaseColor`, `KeePassDatabaseNameChanged`, `KeePassDatabaseDescriptionChanged`, `KeePassSettingsChanged`, `KeePassLastSelectedGroupId`, `KeePassLastTopVisibleGroupId`, `KeePassLastSelectedEntryId`, `KeePassLastTopVisibleEntryId`, `KeePassMasterKeyChanged`, `KeePassMasterKeyChangeRec`, `KeePassMasterKeyChangeForce`, date metadata KeePass | nome, descrizione, default username, `MaintenanceHistoryDays`, `Color`, `DatabaseNameChanged`, `DatabaseDescriptionChanged`, `SettingsChanged` (KDBX 4+), `LastSelectedGroup`, `LastTopVisibleGroup`, `LastSelectedEntry`, `LastTopVisibleEntry`, `MemoryProtection`, `Generator`, `MasterKeyChanged`, `MasterKeyChangeRec`, `MasterKeyChangeForce`, `DefaultUserNameChanged`, `RecycleBinChanged`, `EntryTemplatesGroupChanged` | Conservato con limiti | Descrizione e default username restano protetti nel payload SQLitePass; i cinque default `ProtectTitle`, `ProtectUserName`, `ProtectPassword`, `ProtectURL` e `ProtectNotes` sono conservati come flag opzionali validati e usati nell’export XML. La provenienza KDBX è opzionale, il generator è limitato a 1.024 unità UTF-16, `MaintenanceHistoryDays` è non negativo e `Color` è vuoto oppure `#RRGGBB`; i contatori `MasterKeyChangeRec`/`MasterKeyChangeForce` accettano anche il sentinel KeePass `-1`, rifiutando valori inferiori. Le sei date metadata sono opzionali e vengono lette/scritte come date KeePass bounded; `SettingsChanged` non viene emesso in KDBX 3. Gli UUID di navigazione dei gruppi vengono risolti per percorso solo tra gruppi attivi nel nuovo vault e gli UUID delle voci sono usati solo per il mapping transient; target mancanti, ambigui o nel Cestino non vengono accettati. | `KdbxImportTests`, `KdbxExportTests` |
| `CustomIcons` | `CustomIcons` | Conservato con limiti | Massimo conteggio, bytes per icona e bytes aggregati sono verificati prima di serializzare. | `CustomIconPresentationTests`, `KdbxImportTests` |
| `HistoryMaxItems`, `HistoryMaxSize` | retention history | Conservato con limiti | I valori non rappresentabili o le revisioni oltre policy vengono riportati come perdita controllata. | `ReportsHistoryRemovedBySourceRetentionPolicy` |
| `RecycleBinGroupId` | `RecycleBinUuid` | Conservato con limiti | Il cestino e la sua gerarchia vengono importati; gli elementi cancellati sono esclusi dal flusso di creazione del vault destinazione. | `KdbxImportTests` |
| KDF, cifratura, canary e `FormatVersion` | header KDBX | Conservato con limiti | SQLitePass conserva il proprio formato nativo; KDBX è un boundary cifrato. Algoritmi, header e dimensioni non supportati sono rifiutati prima dell’import. | `KdbxImportTests`, `KdbxExportTests` |

## Campi sconosciuti e perdita controllata

SQLitePass non copia proprietà KeePass non modellate nel payload interno. L’importer accumula invece codici e conteggi `KdbxUnsupported*` nel report di staging; l’operazione può essere confermata dall’utente prima della creazione del vault. Dati corrotti, limiti superati, sintassi non valida e autenticazione fallita seguono percorsi di errore distinti: non vengono convertiti in una perdita normale e non modificano il vault destinazione.

Questa matrice copre il contratto documentale e le fixture automatiche. La verifica di apertura con KeePass reale su più versioni resta una voce separata della Fase 2 e non viene dichiarata completa da questi test.

## CSV KeePass ↔ SQLitePass

| Campo SQLitePass | Colonna CSV | Stato | Perdita/limite | Evidenza |
| --- | --- | --- | --- | --- |
| `CustomFields` | `SQLitePassCustomFields` | Conservato con limiti | La colonna è un’estensione opt-in, contiene un array JSON bounded con nome, valore e marker di protezione, e può essere ignorata da altri importatori CSV. Payload malformati, duplicati, nomi riservati o oltre 1 MiB vengono rifiutati prima della materializzazione. | `CsvFileExportTests`, `AvaloniaVaultTests` |
