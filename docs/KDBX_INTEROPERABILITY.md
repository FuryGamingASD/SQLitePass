# Interoperabilità KDBX

Il vault nativo resta SQLite Format 2. KDBX è un formato di scambio cifrato. L’import legge la sorgente senza modificarla e crea un nuovo vault tramite staging. L’esportazione usa un file temporaneo privato e sostituisce la destinazione solo dopo il completamento.

## Ordine e override URL

Per la [matrice di prova](audit/KEEPASS_PHASE_6_KDBX_REPORT.md) il verifier accetta `create-export <nuovo.kpd> <nuovo.kdbx> --templates --interop-payload --ordered-override` con profilo 4.1 predefinito o `--kdbx31` o `--kdbx40`. La password sintetica passa su stdin. Dopo il salvataggio su un percorso distinto, `verify-ordered-override <copia.kdbx> <nuovo.kpd>` usa la stessa modalità di ingresso e restituisce il profilo effettivo e l’esito del reimport. Usare solo i campioni appositi. KeePassLib 2.61.1 e 2.62 hanno risalvato gli ingressi 3.1 come 4.0, preservando la posizione della voce e il template dell’override. La prova desktop resta distinta.

## Profili verificati

| Versione | Cifrari | KDF | Credenziali |
| --- | --- | --- | --- |
| 3.1 | AES-256, ChaCha20, Twofish-256 | AES-KDF | Password, file chiave, entrambi |
| 4.0 e 4.1 | AES-256, ChaCha20, Twofish-256 | AES-KDF, Argon2d e Argon2id v1.0 e v1.3 | Password, file chiave, entrambi |

Il profilo predefinito resta KDBX 4.1 ChaCha20/Argon2id v1.3. `KdbxExportOptions.Argon2Version` consente di selezionare v1.0 per compatibilità; l’import accetta entrambe le versioni per Argon2d e Argon2id. KDBX specifica `V=0x10` o `V=0x13` e raccomanda v1.3. Il Core espone la versione minore 4.0 tramite `KdbxExportOptions.Kdbx4MinorVersion`. I gruppi con tag, le icone con nome o data, `QualityCheck=False` e i timestamps di `Meta/CustomData/Item` richiedono 4.1. `PreviousParentGroup` è conservato anche nei profili precedenti e da solo non forza 4.1. I profili incompatibili vengono rifiutati prima di sostituire la destinazione. Gli algoritmi di plug-in, i parametri KDF sconosciuti e i parametri Argon2 con segreto o dati associati vengono rifiutati.

## Confini e perdite

| Proprietà | Trattamento |
| --- | --- |
| Ordine diretto delle voci | L’ordine importato da KDBX è conservato come `KeePassSortOrder` opzionale nel payload cifrato di Format 2 e riutilizzato nell’export. I vault Format 2 esistenti senza il campo non richiedono migrazione e usano `CreatedAt` più UUID autenticati come fallback per gruppo. I nuovi record nelle cartelle ordinate ricevono un ordine di append autenticato. Spostamenti e merge riservano l’ordine della destinazione. |
| `PreviousParentGroup` | Preservato per gruppi, voci e revisioni in KDBX 3.1/4.0/4.1. Il riferimento storico non forza il formato 4.1. |
| `QualityCheck` | `False` è preservato per voci correnti e storiche in KDBX 4.1; `True` resta implicito. Un export KDBX 3.1/4.0 viene rifiutato se perderebbe `False`. |
| `Meta/CustomData/Item/LastModificationTime` | Preservato per il CustomData metadata database in KDBX 4.1. Le modifiche ai valori aggiornano il timestamp durante la scrittura autenticata di Format 2. Un export 3.1/4.0 viene rifiutato quando perderebbe una data. KeePass XML non rappresenta questo elemento. |
| Timestamp in `Group/CustomData` o `Entry/CustomData` | Non fanno parte del contratto KDBX documentato da KeePass. Il reader li tratta come proprietà non rappresentate e li conta nel report senza conservare nomi o valori del campo. |
| Header, cifrario, compressione, KDF | Campi obbligatori, dimensioni, duplicati, terminatore e versione validati. Header sconosciuti rifiutati. AES-KDF fino a 20 milioni di round, Argon2 fino a 512 MiB, 10 iterazioni e parallelismo 16. |
| Integrità | KDBX 4 verifica hash e HMAC dell’header e dei blocchi. KDBX 3 verifica i blocchi e, se presente, HeaderHash. La nuova esportazione 3.1 include HeaderHash. |
| Campi protetti | Decodifica nell’ordine XML, inclusa la cronologia. I binary protetti 3.1 vengono consumati prima delle stringhe. Elementi protetti sconosciuti, chiavi duplicate e riferimenti binary invalidi vengono rifiutati. |
| Gruppi, voci, cronologia, icone, navigazione | Conservati entro i limiti descritti nella matrice dati. Le regole di gruppo null/True/False mantengono l’ereditarietà. KeePass serializza i tombstone come `Root/DeletedObjects/DeletedObject`. Il reader accetta anche `Object` per leggere i KDBX prodotti da versioni precedenti di SQLitePass. |
| OTP e riferimenti | I campi KeePass personalizzati `TimeOtp-*` e i riferimenti `{REF:...}` vengono conservati senza reinterpretare il testo. I segreti OTP restano protetti. Il test usa un vettore RFC 6238 sintetico e verifica il codice a un istante fisso. |
| Allegati | Nome, bytes e flag di protezione conservati. KeePass non assegna date individuali. SQLitePass usa la data di importazione e segnala il limite nel report. |
| Cronologia e associazioni | Le revisioni oltre il limite di 50 e la retention del vault, nonché le associazioni oltre il limite, sono segnalate nel report. |
| Proprietà XML non rappresentate | Proprietà o attributi non modellati e timestamps CustomData presenti sotto gruppi o voci sono conteggiati nel report senza nomi o valori. `QualityCheck=False`, `PreviousParentGroup` e il timestamp `Meta/CustomData` sono conservati come descritto sopra. |
| Policy cambio master key | `MasterKeyChanged`, `MasterKeyChangeRec`, `MasterKeyChangeForce` e `MasterKeyChangeForceOnce` sono letti, conservati nel payload autenticato Format 2 ed esportati. I booleani usano la grafia KeePass `True`/`False`, inclusa la forzatura monouso, per compatibilità con il parser KeePass. `-1` significa mai, `0` significa subito. Un rekey riuscito aggiorna la data e cancella il flag monouso. |
| Dati pubblici e commento | PublicCustomData 4.x è conservato come VariantMap bounded, Comment è validato e conservato. L’esportazione 3.1 rifiuta PublicCustomData. |

La matrice [KEEPASS_DATA_CONTRACT_MATRIX](audit/KEEPASS_DATA_CONTRACT_MATRIX.md) descrive i campi del vault e i limiti di conversione. Le proprietà riportate come perdita non vengono ricostruite al successivo export. Un backup del file sorgente resta necessario se servono tali proprietà.

## Verifica

I test `KdbxBoundaryContractTests` coprono tutte le combinazioni della tabella, le tre modalità di credenziale, header e mappe malformati, limiti KDF, ordine dei valori protetti e regole ereditate. `KdbxImportTests` usa fixture indipendenti KeePass 2.62 e 2.61.1. Il test `KdbxProfilesPreserveOtpReferencesAndDeletedObjectsAndKdbx41CustomIcons` verifica il round-trip Core per i profili 3.1, 4.0 e 4.1. Le fixture KeePass prodotte per 3.1, 4.0 e 4.1 sono state lette con KeePassLib 2.61.1.0 e 2.62.0.0 e importate dal Core. Export SQLitePass dei tre profili sono stati aperti con le stesse due versioni di KeePassLib e reimportati dal Core. Il perimetro include allegati, storico, campi protetti, OTP, riferimenti, sequenza di gruppo, tombstone e Cestino. L’icona con nome viene verificata in KDBX 4.1; i template sono verificati negli export di tutti e tre i profili. La GUI KeePass resta un controllo esterno non ancora eseguito: gli archivi portatili ufficiali 2.61.1 e 2.62 sono stati verificati, ma lo strumento UI ha rifiutato l’avvio e le sei combinazioni restano pendenti. Un export sintetico Argon2 v1.0 è stato aperto da KeePass 2.61.1.0 e importato dal Core. KeePass 2.61.1.0 conferma inoltre `QualityCheck=False`, i riferimenti di gruppo precedente, CustomData e timestamp in `Meta/CustomData` nel fixture KDBX 4.1. Vedi il [rapporto di interoperabilità della Fase 6.3](audit/KEEPASS_PHASE_6_KDBX_REPORT.md).

Il verifier WPF include anche un ciclo con finestra nascosta che seleziona un allegato, prepara il draft, chiude il dialogo, salva il vault, chiude la sessione e riapre il file. I casi conservano il marker `Protected`, una rimozione intenzionale resta rimossa e annullamento/lock non scrivono modifiche. Avalonia verifica l’aggiornamento della selezione fra due allegati. Queste prove riguardano il marker nel modello e il round-trip KDBX, senza attribuire al flag una garanzia di protezione della memoria nel processo SQLitePass.

Il comando create-export di SQLitePass.InteropVerifier accetta --kdbx31 o --kdbx40. Il profilo predefinito è 4.1. `--interop-payload` aggiunge campi OTP e riferimenti sintetici, un tombstone e una sequenza di gruppo, oltre a un’icona per 4.1. L’opzione --argon2-v10 produce un export sintetico KDBX 4.1 con `V=0x10`, non è compatibile con KDBX 3.1 e non cambia i default. `Verify-KeePassRealInterop.ps1 -RequireMasterKeyPolicy` controlla con KeePassLib reale i valori 365/730 e il flag monouso nel KDBX esportato. Una regressione verifica inoltre che il writer emetta il booleano KeePass `True`, non il testo XML minuscolo `true`. Per il controllo indipendente usare lo script con Windows PowerShell 5.1 e dati esclusivamente sintetici.

Riferimenti [specifica KDBX](https://keepass.info/help/kb/kdbx.html) e [modifiche KDBX 4.1](https://keepass.info/help/kb/kdbx_4.1.html).

## Recupero da file danneggiati

Dopo un errore di import, Avalonia propone un recupero esplicito in un nuovo vault. Il lettore accetta soltanto il prefisso con controlli integri e voci XML complete. Per KDBX 4 verifica gli HMAC, per KDBX 3 i blocchi e l'HeaderHash XML. Un header non verificabile o l'assenza di voci complete impedisce il recupero. Il file originale resta invariato. Le voci successive al danno possono mancare. [Inventario](KEEPASS_IMPORT_INVENTORY.md).
