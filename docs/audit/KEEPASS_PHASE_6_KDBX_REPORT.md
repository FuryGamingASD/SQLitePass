# Rapporto d’interoperabilità KDBX della Fase 6.3

## Verifiche API del 2 gennaio 2027 · `12f75bf` da #315

[CI Windows](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53312138161) e prove sintetiche senza interfaccia. Il workflow [KeePass API interoperability](../../.github/workflows/keepass-interop.yml) confronta lo SHA-256 dei pacchetti portatili con i valori fissati prima di estrarli. I due script di ricerca vengono eseguiti in Windows PowerShell 5.1 sul runner. Non serve cambiare la policy locale.

| KeePassLib e log | SHA-256 di KeePass.exe | SearchFields | XPath | Copie KDBX rilette in SQLitePass |
| --- | --- | --- | --- | --- |
| [2.61.1.0](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53312138161/job/165101477245) | `04D29636C393F0C1FC99FF739295494BE3ADEFDED93271E44591E8E300225A5A` | 5/5 | 6/6 | 3/3 |
| [2.62.0.0](https://github.com/FuryGamingASD/SQLitePass/actions/runs/53312138161/job/165101477658) | `AFB89B74AE1B8519F483D600095F4DF8D86628178AF6ACDC5F2B23888C89C3F3` | 5/5 | 6/6 | 3/3 |

**Voce 4 · 4/4 esecuzioni API, 22 casi.** I due job coprono i campi e gli esempi XPath degli script. Le sei osservazioni desktop richieste dal criterio restano da raccogliere.

**6.3 e voce 12 · 6/6 via API, 0/6 desktop per ciascuna.** [Verify-KeePassOrderedOverride.ps1](../../scripts/Verify-KeePassOrderedOverride.ps1) usa PowerShell 7 su Windows e compila [un processo .NET Framework](../../scripts/KeePassOrderedOverrideProbe.cs) per la versione specificata. Il verifier genera tre export con indici nativi 0, 17, 18. KeePassLib controlla i tre fratelli, l’URL e il template, poi scrive copie distinte. Per ogni copia il verifier controlla il piano, importa in un nuovo vault SQLite e rilegge le voci del gruppo identificato dall’UUID di origine. Gli indici KDBX consecutivi conservano l’ordine relativo. Con entrambi i produttori si osserva **3.1 → 4.0, 4.0 → 4.0, 4.1 → 4.1**. Registrare sempre il profilo di uscita osservato. Questi controlli riguardano il percorso di persistenza, senza attivare il launcher o osservare la GUI.

**Voce 13 · lettura locale 4/4, import desktop 0/4.** Sui due CSV sintetici di `3224f7f`, il lettore `KeePass.DataExchange.CsvStreamReaderEx` di entrambe le versioni ha restituito intestazione e una riga di 5 o 7 campi. Confronto campo per campo con il modulo Python `csv` dopo normalizzazione CRLF, UTF-8, virgola, virgolette doppie, escape con barra inversa e spazi conservati. Questo controllo locale separato dalla CI lascia da verificare la destinazione dei campi nel database, inclusi Group e l’estensione custom.

### Uso delle prove

Si possono raccogliere le dodici osservazioni KDBX in sei aperture usando i nuovi ingressi descritti sotto. Registrare separatamente il risultato generale e quello dell’override. La tabella storica di #281 e gli export senza override conservano la propria provenienza. Gli hash delle nuove copie sono specifici di ogni esecuzione.

## Verifica su `90bb526` dopo #312–#314

L’ordine batch corrisponde a quello sequenziale negli otto casi originali. Con B esplicita a 1 o 17, gli indici persistiti di A, B, C sono rispettivamente `0,1,2` e `0,17,18`. XPath trova B in seconda posizione e l’export conserva A, B, C. Le quattro prove permanenti aggiuntive includono rollback con retry e riapertura. [Esiti del controllo](KEEPASS_PHASE_6_REVIEW_DOSSIER.md).

**Limite delle fixture.** La lettura Core dei tre export `9e239b8` elencati sotto conferma in ciascuno due voci attive nello stesso gruppo e due cestinate. Nessuna voce attiva contiene un OverrideURL. Sono utilizzabili per i controlli generali 6.3. Per la voce 12 occorrono copie sintetiche con il campo valorizzato.

**Controllo temporaneo aggiuntivo, 3/3.** In un gruppo sintetico con A e C automatiche e B esplicita a 17, valorizzare su B l’URL ordinario e un OverrideURL HTTPS distinguibile con `{URL:HOST}`. Esportare separatamente 3.1, 4.0 e 4.1. In ogni profilo il lettore KDBX e il piano di import Core hanno conservato sia l’ordine A, B, C sia il template esatto su B. Il controllo riguarda la lettura del file prima di un salvataggio esterno. GUI KeePass **0/6**.

### Come raccogliere le prove mancanti

1. Per ciascuna coppia della matrice seguire la scheda manuale sotto. Registrare versione reale, SHA del codice e del file, ordine dei fratelli, dati verificati e avvisi. Conservare la provenienza `9e239b8` se si riusano gli export esistenti.
2. Per la voce 4 usare gli esiti API già registrati sopra di `scripts/Verify-KeePassSearchFieldsInterop.ps1` e `scripts/Verify-KeePassXPathInterop.ps1`. Annotare a parte le sei osservazioni GUI.
3. Per la voce 12 verificare il campo non vuoto prima della prova, aprire la copia dedicata in ciascun client, salvare su un percorso nuovo e reimportare con Core. Controllare template e ordine. Registrare il profilo effettivamente salvato e gli hash di ingresso e uscita. Non aprire la destinazione durante la verifica di persistenza. La prova del launcher Avalonia usa un ricevitore loopback separato.
4. Registrare separatamente anche i quattro import CSV, con entrambi i client e i due tracciati a cinque e sette colonne. Nessun dato reale, segreto, file di vault o log grezzo nel repository.

**Provenienza degli export manuali · lotto corrente.** I tre file della cartella `artifacts/verification/phase63-manual-current-main9e239b8-20270101-160125` sono stati prodotti dal candidato `9e239b8`; i byte e gli SHA-256 sono stati ricalcolati e corrispondono a `six-gui-results.csv`. KDBX 3.1: 3.182 byte, `012A9796C915A3E9C5EF58BB5DDB5FBE618B877E62AEDED7BC4CED944774CB31`. KDBX 4.0: 3.002 byte, `D53453ED5131757A6CC8A0A2CD1BCB0DFF25FD52BEFE663B76627430A8F5C795`. KDBX 4.1: 3.129 byte, `78A54E7BC9523E548ABB45323EB31009C5411FFD219F468131D476C17F401ABE`. Il lotto ordine/XPath non cambia il codice di esportazione, quindi questi artefatti non sono stati rigenerati. Il CSV continua a segnare tutte le sei combinazioni GUI come non eseguite. L’operatore ha comunicato che non può svolgere ora le sei aperture desktop.

**Riesecuzione locale sul main `016c672` · 1 gennaio 2027.** Gli SHA-256 dei tre export sono stati ricalcolati di nuovo e corrispondono ai valori sopra. La diff di #307 non modifica i sorgenti dell’export KDBX o XML, quindi non è stato necessario rigenerare gli artefatti. Debug e Release passano **1.180/1.180** test. KeePass 2.62 è installato, ma il tool desktop ha rifiutato l’avvio dell’app con il messaggio `product policy blocks this app`; nessun file è stato aperto tramite KeePass GUI. Windows PowerShell 5.1.26100.10248 ha restituito policy effettiva Restricted, con tutti gli scope Undefined. I due script di interoperabilità non sono stati avviati e la policy non è stata modificata. Le sei aperture GUI e gli script KeePass restano pendenti, con risultato GUI invariato **0/6**.

**Aggiornamento 1 gennaio 2027 · ordine delle voci e Format 2.** Il lotto XPath aggiunge un campo opzionale `KeePassSortOrder` nel payload cifrato Format 2. L’import KDBX usa l’ordine diretto delle voci sorgente, l’export emette le voci nello stesso ordine e i test Core controllano il round-trip dopo la riapertura del vault. Payload Format 2 precedenti senza il campo sono deserializzati senza migrazione e usano un fallback deterministico su `CreatedAt` e UUID autenticati. Le suite Debug e Release passano **1.159/1.159**. La verifica automatica aggiunge copertura per la struttura XML esportata, ma non cambia lo stato desktop: KeePass 2.61.1/2.62 × KDBX 3.1/4.0/4.1 resta **0/6 GUI osservate**.

## Stato 6.3 · sei prove desktop da eseguire

**Sessione del 31 dicembre 2026 alle 12:31 UTC.** Windows ha KeePass Password Safe 2.62 installato, con `KeePass.exe` versione `2.62.0.0`, ma nessun processo KeePass è in esecuzione e il comando non è nel `PATH`. KeePass 2.61.1 non risulta installato. Il tentativo di avviare l’applicazione installata tramite lo strumento UI è stato bloccato dalla policy del prodotto prima dell’apertura di una finestra. Non si prova un altro percorso di avvio per aggirare il blocco. Gli archivi portatili ufficiali 2.61.1 e 2.62 erano stati verificati per dimensione e SHA-256 contro la pagina ufficiale, ma nessuna GUI è stata osservata. KeePassXC non sostituisce la prova richiesta. Restano pendenti tutte le sei coppie. Su Windows sono stati ricontrollati gli SHA-256 delle tre fixture sotto indicati e gli header dei tre nuovi export. In processi Windows PowerShell 5.1 separati per versione, [Verify-KeePassRealInterop.ps1](../../scripts/Verify-KeePassRealInterop.ps1) ha prodotto quattro esiti per coppia versione/profilo. KeePassLib ha aperto sia la fixture sia l’export, il verifier Core ha letto i due piani d’importazione. Le prove xUnit controllano anche la creazione e la lettura di vault autenticati.

**Confronto fra sessioni · 31 dicembre 2026.** La sessione di #299 riportava DisplayVersion `2.62` e FileVersion/ProductVersion `2.62.0.0`. La verifica su `a46d96d` alle 17:58 UTC ha rilevato DisplayVersion `2.61.1` nella chiave di disinstallazione HKLM sotto `WOW6432Node`. Il file `C:\Program Files\KeePass Password Safe 2\KeePass.exe` ha FileVersion e ProductVersion `2.61.1.0` e SHA-256 `04D29636C393F0C1FC99FF739295494BE3ADEFDED93271E44591E8E300225A5A`. L’hash coincide con quello della verifica precedente su `e823544`. La causa della differenza fra sessioni è sconosciuta.

**Preflight ambiente disponibile · 31 dicembre 2026 alle 23:23 UTC.** Il registro uninstall riporta KeePass Password Safe 2.62. Il file installato `C:\Program Files\KeePass Password Safe 2\KeePass.exe` ha FileVersion `2.62.0.0`, dimensione 3.271.000 byte e SHA-256 `AFB89B74AE1B8519F483D600095F4DF8D86628178AF6ACDC5F2B23888C89C3F3`. In Downloads è presente `C:\Users\vboxuser\Downloads\KeePass-2.61.1-Setup.exe`, FileVersion `2.61.1.0`, dimensione 4.593.544 byte e SHA-256 `9923A8B228FE3D8FBE46979991F45D7E0D63F649766596DA191EB879B293D38D`. L’installer non è stato avviato e l’eseguibile installato non è stato usato per aprire un KDBX. Il preflight non risolve la differenza fra sessioni e non modifica il risultato **0/6 GUI**. La skill locale `computer-use` vieta l’automazione di applicazioni password manager; per completare la matrice serve un operatore che esegua la scheda manuale sotto.

Per ogni prova registrare versione, SHA-256 e origine del binario effettivamente aperto nella sessione. Un inventario delle installazioni non conta come apertura di un file KDBX. Restano **0/6** prove GUI osservate.

| Profilo | Lettori KeePassLib 2.61.1.0 e 2.62.0.0 | Byte e SHA-256 del nuovo export sintetico | KeePass desktop 2.61.1 / 2.62 |
| --- | --- | --- | --- |
| 3.1 | Fixture 2/2, export 2/2 | 2.974 · `A45B72711C906F8B745491B2AB76FEC59C4B1823A0CF0A4F916FB61A3C72ED3A` | Da eseguire / da eseguire |
| 4.0 | Fixture 2/2, export 2/2 | 2.725 · `B4DE28DBE7BD260741E6907F97B341AF8D0960C678DB5652F70A6D8A7B37363F` | Da eseguire / da eseguire |
| 4.1 | Fixture 2/2, export 2/2 | 2.858 · `A8028C34B979F10D929E2D2D234D95EB66D45D971D28478D3FEDDEBCC0090EC6` | Da eseguire / da eseguire |

La colonna KeePass desktop è la verifica pendente. Non attribuire un esito positivo alla sola apertura con KeePassLib.

Gli export sono generati ex novo e possono variare di dimensione e hash. Confrontare i dati logici. Per riprodurre le verifiche storiche sugli export originali usare i controlli `-RequireAttachment -RequireHistory -ExpectedSourceHistoryBytes 1747 -RequireInteropPayload -RequireExportRecycleBin -RequireExportTemplates` e aggiungere `-RequireCustomIcons` per 4.1. Impostare titolo e tag per sorgente ed export secondo la [guida alle fixture](../../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md). Le suite includono anche il rifiuto delle proprietà 4.1 non rappresentabili nel profilo 4.0, le sequenze ereditate e la lettura dei due nomi XML dei tombstone.

### Scheda per il controllo manuale residuo

1. In una sessione Windows isolata, fare checkout dello SHA candidato, verificare `dotnet --version` come `10.0.404`, quindi eseguire `dotnet restore SQLitePass.InteropVerifier/SQLitePass.InteropVerifier.csproj --locked-mode` e `dotnet build SQLitePass.InteropVerifier/SQLitePass.InteropVerifier.csproj -c Release --no-restore --warnaserror`. Non ripetere la matrice KeePassLib/Core già verificata.
2. In PowerShell 7 usare percorsi nuovi e una password sintetica nota all’operatore, fornita al verifier solo su stdin.

   ```powershell
   $verifier = (Resolve-Path 'SQLitePass.InteropVerifier/bin/Release/net10.0/SQLitePass.InteropVerifier.dll').Path
   $OutputEncoding = [Text.UTF8Encoding]::new($false)
   $key = Read-Host 'Chiave sintetica di prova' -AsSecureString
   $syntheticPassword = [System.Net.NetworkCredential]::new('', $key).Password
   $caseRoot = Join-Path $env:TEMP ('phase63-' + [Guid]::NewGuid().ToString('N'))
   $null = New-Item -ItemType Directory -Path $caseRoot
   $cases = @(
       @{ Profile = '31'; Switch = '--kdbx31' },
       @{ Profile = '40'; Switch = '--kdbx40' },
       @{ Profile = '41'; Switch = $null }
   )
   foreach ($case in $cases) {
       $vault = Join-Path $caseRoot "vault-$($case.Profile).kpd"
       $export = Join-Path $caseRoot "export-$($case.Profile).kdbx"
       $arguments = @($verifier, 'create-export', $vault, $export, '--interop-payload', '--templates', '--ordered-override')
       if ($case.Switch) { $arguments += $case.Switch }
       $syntheticPassword | & dotnet @arguments
       if ($LASTEXITCODE -ne 0) { throw "Export KDBX $($case.Profile) fallito." }
       $syntheticPassword | & dotnet $verifier verify-ordered-override $export (Join-Path $caseRoot "before-$($case.Profile).kpd")
       if ($LASTEXITCODE -ne 0) { throw "Controllo iniziale fallito." }
       Get-FileHash -LiteralPath $export -Algorithm SHA256
   }
   ```

   La cartella casuale è privata dell’operatore e contiene solo file sintetici. Conservare il percorso e gli SHA-256 per il rapporto. La password non va aggiunta agli argomenti o ai log.
3. Eseguire i binari portatili verificati `KeePass-2.61.1/KeePass.exe` e `KeePass-2.62/KeePass.exe` in una sessione Windows controllabile, senza installarli. Se lo strumento UI o l’ambiente operativo rifiuta l’avvio, lasciare tutte le coppie non eseguite e riportare il blocco. Aprire ciascun export in KeePass desktop **2.61.1** e **2.62**, per sei coppie totali. Autenticare con la password sintetica. Controllare gruppi, Cestino, template, allegati, storico, campi protetti, riferimenti, configurazione OTP, sequenza di gruppo e icona personalizzata nel profilo 4.1. Registrare errori e avvisi. Non inserire dati reali e non acquisire schermate con valori.
4. Controllare nel gruppo General la sequenza originale `Synthetic first sibling`, `SQLitePass interop fixture`, `Synthetic last sibling` senza ordinamento per colonna. Sulla voce centrale verificare `https://example.invalid/synthetic/{URL:HOST}` senza aprirlo. Salvare una copia distinta per ogni versione e profilo, mantenendo la chiave sintetica. In PowerShell assegnare a `$copy` il percorso della copia e a `$fresh` quello di un nuovo file .kpd. Eseguire `$syntheticPassword | & dotnet $verifier verify-ordered-override $copy $fresh`. Richiedere codice di uscita zero e `OrderAndOverrideVerified=true`. Annotare `Profile`, data UTC, operatore, versione effettiva, SHA del codice, hash di ingresso e uscita, avvisi ed evidenza redatta. Chiudere la sessione di prova e rimuovere i dati temporanei dopo la raccolta. Lasciare aperte le combinazioni non osservate. Non allegare vault, password o log grezzi.

## Evidenze originali di #281

**Batch** — PR #281, `codex/phase6-kdbx-real-interop`. Il lotto aggiorna il boundary KDBX e le fixture con soli dati sintetici. SQLite Format 2, schema SQLite e `user_version` non cambiano. Le 14 voci parziali restano aperte.

## Regressione corretta

KeePass serializza i tombstone sotto `Root/DeletedObjects/DeletedObject`. Il parser e il writer SQLitePass usavano il nome `Object`, che veniva accettato dai test del round-trip interno ma non era interoperabile con KeePass. Il writer ora emette `DeletedObject`. Il parser legge sia `DeletedObject` sia il precedente `Object`, così i vecchi export SQLitePass restano importabili. Una regressione permanente copre entrambe le forme XML e il round-trip dei tombstone.

## Ambiente e provenienza

Gli archivi portabili sono stati scaricati dalla [pagina ufficiale KeePass](https://keepass.info/download.html) e verificati con SHA-256 e dimensione contro la [pagina ufficiale d’integrità](https://keepass.info/integrity.html) prima dell’estrazione. Non sono stati installati.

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

La GUI KeePass resta **non eseguita**. La sessione iniziale disponeva di una sessione Windows interattiva e degli archivi portatili ufficiali 2.61.1 e 2.62 verificati, ma lo strumento UI ha rifiutato l’avvio dei binari prima dell’apertura di una finestra. Nessuna prova desktop è stata eseguita e tutte le sei combinazioni restano pendenti. Un operatore in una sessione controllabile può seguire la procedura sopra senza installazione.

La matrice KeePassLib è stata eseguita su Windows. La matrice automatizzata Windows/Linux della Fase 6.1 resta distinta e archiviata nel rapporto [KEEPASS_PHASE_6_PLATFORM_MATRIX](KEEPASS_PHASE_6_PLATFORM_MATRIX.md). Questo batch non prova la GUI KeePass su Windows o Linux, dispositivi di accessibilità, né altri produttori KDBX. L’interoperabilità WebDAV con server reali resta una verifica separata.

Format 2 e la compatibilità dei vault esistenti non cambiano. Delle 14 voci iniziali, [otto restano parziali](KEEPASS_PHASE_6_PARTIALS_INVENTORY.md). Consultare il [dossier 6.4](KEEPASS_PHASE_6_REVIEW_DOSSIER.md) prima di proporre il mandato.

Dettagli riproducibili e aggiornamenti si trovano nella [guida KDBX](../KDBX_INTEROPERABILITY.md), nella [provenienza delle fixture](../../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md) e nel [piano della Fase 6](KEEPASS_PHASE_6_PLAN.md).
