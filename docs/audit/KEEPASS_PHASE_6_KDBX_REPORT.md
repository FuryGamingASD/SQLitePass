# Rapporto d’interoperabilità KDBX della Fase 6.3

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

La GUI KeePass non è stata verificata. Due tentativi di avvio non hanno esposto una finestra controllabile nella sessione. La skill `computer-use` vieta l’automazione di applicazioni password manager, quindi non sono state inviate password né interagito con il vault tramite la GUI. KeePassLib e Core forniscono evidenza di parsing e round-trip, ma non sostituiscono l’apertura con KeePass desktop. Questa combinazione resta **non eseguita** e separata dai test passati.

La matrice KeePassLib è stata eseguita su Windows. La matrice automatizzata Windows/Linux della Fase 6.1 resta distinta e archiviata nel rapporto [KEEPASS_PHASE_6_PLATFORM_MATRIX](KEEPASS_PHASE_6_PLATFORM_MATRIX.md). Questo batch non prova la GUI KeePass su Windows o Linux, dispositivi di accessibilità, né altri produttori KDBX. L’interoperabilità WebDAV con server reali resta una verifica separata.

Format 2 e la compatibilità dei vault esistenti non cambiano. Nessuna delle 14 funzionalità parziali è promossa. La casella successiva è 6.4. Il dossier può essere preparato in locale, mentre l’incarico di revisione indipendente e l’eventuale spesa restano soggetti ad autorizzazione. La Fase 7 non è iniziata.

Dettagli riproducibili e aggiornamenti si trovano nella [guida KDBX](../KDBX_INTEROPERABILITY.md), nella [provenienza delle fixture](../../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md) e nel [piano della Fase 6](KEEPASS_PHASE_6_PLAN.md).
