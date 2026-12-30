# Rapporto d’interoperabilità KDBX della Fase 6.3

## Riscontro su main dopo #281 · `2ab11ea`

**6.3 aperta per il controllo desktop.** Su Windows sono stati ricontrollati gli SHA-256 dei due archivi portabili e delle tre fixture sotto indicati, oltre agli header dei tre nuovi export. In processi Windows PowerShell 5.1 separati per versione, [Verify-KeePassRealInterop.ps1](../../scripts/Verify-KeePassRealInterop.ps1) ha prodotto quattro esiti per coppia versione/profilo. KeePassLib ha aperto sia la fixture sia l’export, il verifier Core ha letto i due piani d’importazione. Le prove xUnit controllano anche la creazione e la lettura di vault autenticati.

| Profilo | Lettori KeePassLib 2.61.1.0 e 2.62.0.0 | Byte e SHA-256 del nuovo export sintetico | KeePass desktop 2.61.1 / 2.62 |
| --- | --- | --- | --- |
| 3.1 | Fixture 2/2, export 2/2 | 2.974 · `A45B72711C906F8B745491B2AB76FEC59C4B1823A0CF0A4F916FB61A3C72ED3A` | Da eseguire / da eseguire |
| 4.0 | Fixture 2/2, export 2/2 | 2.725 · `B4DE28DBE7BD260741E6907F97B341AF8D0960C678DB5652F70A6D8A7B37363F` | Da eseguire / da eseguire |
| 4.1 | Fixture 2/2, export 2/2 | 2.858 · `A8028C34B979F10D929E2D2D234D95EB66D45D971D28478D3FEDDEBCC0090EC6` | Da eseguire / da eseguire |

Gli export sono generati ex novo e possono variare di dimensione e hash. Confrontare i dati logici. Oltre ai flag di creazione sotto, usare i controlli `-RequireAttachment -RequireHistory -ExpectedSourceHistoryBytes 1747 -RequireInteropPayload -RequireExportRecycleBin -RequireExportTemplates` e aggiungere `-RequireCustomIcons` per 4.1. Impostare titolo e tag per sorgente ed export secondo la [guida alle fixture](../../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md). Le suite includono anche il rifiuto delle proprietà 4.1 non rappresentabili nel profilo 4.0, le sequenze ereditate e la lettura dei due nomi XML dei tombstone.

### Scheda per il controllo manuale residuo

1. Un operatore in una sessione isolata genera nuovi export sintetici dal commit candidato con `SQLitePass.InteropVerifier create-export` e le opzioni della tabella originale. Usare percorsi nuovi e una credenziale sintetica via stdin. Annotare SHA del codice, sistema, versioni, profili e hash dei file effettivamente aperti.
2. Aprire copie dei tre export nelle due versioni desktop della matrice. Controllare gruppi, Cestino, modelli, allegati, storico, campi protetti, riferimenti, configurazione OTP, sequenza di gruppo e icona 4.1. Segnalare errori e avvisi. Registrare separatamente i dati osservabili solo tramite libreria, come i tombstone.
3. Per ogni combinazione conservare data, operatore, esito e riferimento a una prova priva di segreti. Se si effettua un salvataggio, usare un nuovo file e verificarne la reimportazione Core. Lasciare aperte le combinazioni senza prova. Non allegare vault, credenziali o schermate con valori.

## Evidenze originali di #281

**Batch** — PR #281, `codex/phase6-kdbx-real-interop`. Il lotto aggiorna il boundary KDBX e le fixture con soli dati sintetici. SQLite Format 2, schema SQLite e `user_version` non cambiano. Le 14 voci parziali restano aperte.

## Regressione corretta

KeePass serializza i tombstone sotto `Root/DeletedObjects/DeletedObject`. Il parser e il writer SQLitePass usavano il nome `Object`, che veniva accettato dai test del round-trip interno ma non era interoperabile con KeePass. Il writer ora emette `DeletedObject`. Il parser legge sia `DeletedObject` sia il precedente `Object`, così i vecchi export SQLitePass restano importabili. Una regressione permanente copre entrambe le forme XML e il round-trip dei tombstone.

## Ambiente e provenienza

Gli archivi portabili ufficiali sono stati verificati con SHA-256 prima dell’uso.

| KeePass | Versione rilevata | SHA-256 archivio ufficiale |
| --- | --- | --- |
| KeePass 2.61.1 | 2.61.1.0 | `3952354DB9B117E906F7CD4F9F5591065B95186472370DA47F46F3E246FEA864` |
| KeePass 2.62 | 2.62.0.0 | `49B008E4CA9E9DB9CB22E1173EC0F7676235B5309D7B47213CF81010CD1BBEED` |

Le fixture producer contengono una voce sintetica, gruppo con sequenza Auto-Type, password protetta, TOTP protetto dal vettore RFC 6238, template `{REF:...}`, attachment, una revisione storica e un tombstone. Il profilo 4.1 include una custom icon nominata e assegnata al gruppo e alla voce. La fixture 4.1 è stata risalvata da KeePass 2.61.1.0 partendo dalla fixture 4.0 di KeePass 2.62.

| Producer | Profilo | File | Bytes | SHA-256 |
| --- | --- | --- | ---: | --- |
| KeePass 2.62.0.0 | KDBX 3.1 | `real-keepass-2.62-kdbx3-fixture.kdbx` | 2.174 | `B36BBCD41F72126D5069CE03CAAFD849EC73A8EF3269E7477FE1749CBC35D967` |
| KeePass 2.62.0.0 | KDBX 4.0 | `real-keepass-2.62-fixture.kdbx` | 2.231 | `B77DE8F32998CE628C9B9C571F3F7149439E23A06121E438AA8539387AC20426` |
| KeePass 2.61.1.0 | KDBX 4.1 | `real-keepass-2.61.1-kdbx41-fixture.kdbx` | 2.391 | `181F468AB86ADEA61B2B941420AD41E05BE92373B21AB2EBF7FBB8C3CCB54E00` |

Il test `ImportsRichKeePassProducerFixtureIntoAuthenticatedVault` apre ogni fixture con il Core, crea un nuovo vault autenticato, legge lo snapshot e controlla i campi importati. Verifica inoltre che i segreti OTP e password non compaiano in chiaro nei file cifrati. KeePassLib 2.61.1.0 e 2.62.0.0 leggono tutti e tre i profili. `PwEntry.GetSize()` riporta 1.747 byte per la revisione storica sintetica in ciascuna fixture.

## Matrice degli export SQLitePass

Il verifier ha creato tre file temporanei con `--interop-payload --templates`. Il parametro aggiunge un tombstone, OTP protetto, riferimento e sequenza di gruppo. Il 4.1 aggiunge anche l’icona. I file sono rimasti nella directory temporanea locale e non sono inclusi nel commit.

| Profilo | Bytes | SHA-256 | Opzioni |
| --- | ---: | --- | --- |
| KDBX 3.1 | 2.990 | `6D6C6BB7BFCD75E209E4273A581098DB8FE1C99C9CB9036993DF4F63066EE814` | `--kdbx31 --interop-payload --templates` |
| KDBX 4.0 | 2.731 | `C44DC4CE4BD98EA819E83B7E04D83525227A1644A324394343AAE37C986F3B7D` | `--kdbx40 --interop-payload --templates` |
| KDBX 4.1 | 2.880 | `6D3A891A0B8E39E9F619EE2A97B0EF636D77D157DCAC086A01AC3672C584C0E8` | `--interop-payload --templates` |

KeePassLib 2.61.1.0 e 2.62.0.0 leggono i tre export. Lo script controlla la voce, password protetta, attachment, history, Recycle Bin, template, OTP, riferimento, sequenza del gruppo e tombstone. Il profilo 4.1 controlla anche le referenze dell’icona del gruppo e della voce. Il Core reimporta gli export e ripete i controlli disponibili dal piano d’importazione.

## Verifiche automatizzate

| Verifica | Comando o evidenza | Esito |
| --- | --- | --- |
| Test mirati KDBX | Fixture producer, profili round-trip, tombstone e compatibilità XML | 8/8 |
| Suite Debug | `dotnet test SQLitePass.slnx --no-restore --verbosity minimal` | 1.130/1.130 |
| Build Release shared | `dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror` | Completata, zero warning |
| Build Release Legacy WPF | `dotnet build SQLitePass.LegacyWpf.slnx -c Release --no-restore --warnaserror` | Completata, zero warning |
| Suite Release | `dotnet test SQLitePass.slnx -c Release --no-restore --verbosity minimal` | 1.130/1.130 |
| Verifica whitespace | `git diff --check` | Passata |
| KeePassLib/Core producer matrix | 3 profili × 2 versioni reader | 6/6 combinazioni |
| KeePassLib/Core SQLitePass export matrix | 3 profili × 2 versioni reader | 6/6 combinazioni |

`ExpectedTests` è aggiornato a 1.130. I tre casi di profilo aggiunti alla suite e la regressione sul nome XML sono conteggiati. I test temporanei della matrice non incrementano la suite.

## Verifiche esterne e limiti

La GUI KeePass resta **non eseguita**. Nei due tentativi originali mancava una finestra controllabile. Il controllo successivo ha usato le librerie, senza automatizzare il desktop.

La matrice KeePassLib è stata eseguita su Windows. La matrice automatizzata Windows/Linux della Fase 6.1 resta distinta e archiviata nel rapporto [KEEPASS_PHASE_6_PLATFORM_MATRIX](KEEPASS_PHASE_6_PLATFORM_MATRIX.md). Questo batch non prova la GUI KeePass su Windows o Linux, dispositivi di accessibilità, né altri produttori KDBX. L’interoperabilità WebDAV con server reali resta una verifica separata.

Format 2 e la compatibilità dei vault esistenti non cambiano. Le 14 parziali restano aperte. Consultare il [dossier 6.4](KEEPASS_PHASE_6_REVIEW_DOSSIER.md) prima di proporre il mandato.

Dettagli riproducibili e aggiornamenti si trovano nella [guida KDBX](../KDBX_INTEROPERABILITY.md), nella [provenienza delle fixture](../../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md) e nel [piano della Fase 6](KEEPASS_PHASE_6_PLAN.md).
