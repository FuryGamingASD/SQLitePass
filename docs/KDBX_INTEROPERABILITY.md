# Interoperabilità KDBX

Il vault nativo resta SQLite Format 2. KDBX è un formato di scambio cifrato. L’import legge la sorgente senza modificarla e crea un nuovo vault tramite staging. L’esportazione usa un file temporaneo privato e sostituisce la destinazione solo dopo il completamento.

## Profili verificati

| Versione | Cifrari | KDF | Credenziali |
| --- | --- | --- | --- |
| 3.1 | AES-256, ChaCha20, Twofish-256 | AES-KDF | Password, file chiave, entrambi |
| 4.0 e 4.1 | AES-256, ChaCha20, Twofish-256 | AES-KDF, Argon2d e Argon2id v1.3 | Password, file chiave, entrambi |

Il profilo predefinito resta KDBX 4.1 ChaCha20/Argon2id. Il Core espone la versione minore 4.0 tramite KdbxExportOptions.Kdbx4MinorVersion. I gruppi con tag e le icone con nome o data richiedono 4.1. I profili incompatibili vengono rifiutati prima di sostituire la destinazione. Gli algoritmi di plug-in, i parametri KDF sconosciuti e i parametri Argon2 con segreto o dati associati vengono rifiutati.

## Confini e perdite

| Proprietà | Trattamento |
| --- | --- |
| Header, cifrario, compressione, KDF | Campi obbligatori, dimensioni, duplicati, terminatore e versione validati. Header sconosciuti rifiutati. AES-KDF fino a 20 milioni di round, Argon2 fino a 512 MiB, 10 iterazioni e parallelismo 16. |
| Integrità | KDBX 4 verifica hash e HMAC dell’header e dei blocchi. KDBX 3 verifica i blocchi e, se presente, HeaderHash. La nuova esportazione 3.1 include HeaderHash. |
| Campi protetti | Decodifica nell’ordine XML, inclusa la cronologia. I binary protetti 3.1 vengono consumati prima delle stringhe. Elementi protetti sconosciuti, chiavi duplicate e riferimenti binary invalidi vengono rifiutati. |
| Gruppi, voci, cronologia, icone, navigazione | Conservati entro i limiti descritti nella matrice dati. Le regole di gruppo null/True/False mantengono l’ereditarietà. DeletedObjects è scritto sotto Root; il vecchio percorso Meta resta leggibile. |
| Allegati | Nome, bytes e flag di protezione conservati. KeePass non assegna date individuali. SQLitePass usa la data di importazione e segnala il limite nel report. |
| Cronologia e associazioni | Le revisioni oltre il limite di 50 e la retention del vault, nonché le associazioni oltre il limite, sono segnalate nel report. |
| Proprietà XML non rappresentate | QualityCheck disabilitato, PreviousParentGroup, timestamp degli elementi CustomData e proprietà o attributi sconosciuti sono conteggiati nel report di importazione. I nomi e i valori sconosciuti non sono inclusi nel report. Il valore predefinito QualityCheck=True è implicito. |
| Policy cambio master key | `MasterKeyChanged`, `MasterKeyChangeRec`, `MasterKeyChangeForce` e `MasterKeyChangeForceOnce` sono letti, conservati nel payload autenticato Format 2 ed esportati. I booleani usano la grafia KeePass `True`/`False`, inclusa la forzatura monouso, per compatibilità con il parser KeePass. `-1` significa mai, `0` significa subito. Un rekey riuscito aggiorna la data e cancella il flag monouso. |
| Dati pubblici e commento | PublicCustomData 4.x è conservato come VariantMap bounded, Comment è validato e conservato. L’esportazione 3.1 rifiuta PublicCustomData. |

La matrice [KEEPASS_DATA_CONTRACT_MATRIX](audit/KEEPASS_DATA_CONTRACT_MATRIX.md) descrive i campi del vault e i limiti di conversione. Le proprietà riportate come perdita non vengono ricostruite al successivo export. Un backup del file sorgente resta necessario se servono tali proprietà.

## Verifica

I test KdbxBoundaryContractTests coprono tutte le combinazioni della tabella, le tre modalità di credenziale, header e mappe malformati, limiti KDF, ordine dei valori protetti e regole ereditate. KdbxImportTests usa fixture indipendenti KeePass 2.62 e 2.61.1. Il verifier reale apre gli export sintetici 3.1, 4.0 e 4.1 con KeePass 2.60 e 2.61.1 e li reimporta nel Core.

Il comando create-export del progetto SQLitePass.InteropVerifier accetta --kdbx31 o --kdbx40. Il profilo predefinito è 4.1. `Verify-KeePassRealInterop.ps1 -RequireMasterKeyPolicy` controlla con KeePassLib reale i valori 365/730 e il flag monouso nel KDBX esportato. Una regressione verifica inoltre che il writer emetta il booleano KeePass `True`, non il testo XML minuscolo `true`. Per il controllo indipendente usare lo script con Windows PowerShell 5.1 e dati esclusivamente sintetici.

Riferimenti [specifica KDBX](https://keepass.info/help/kb/kdbx.html) e [modifiche KDBX 4.1](https://keepass.info/help/kb/kdbx_4.1.html).

## Recupero da file danneggiati

Dopo un errore di import, Avalonia propone un recupero esplicito in un nuovo vault. Il lettore accetta soltanto il prefisso con controlli integri e voci XML complete. Per KDBX 4 verifica gli HMAC, per KDBX 3 i blocchi e l'HeaderHash XML. Un header non verificabile o l'assenza di voci complete impedisce il recupero. Il file originale resta invariato. Le voci successive al danno possono mancare. [Inventario](KEEPASS_IMPORT_INVENTORY.md).
