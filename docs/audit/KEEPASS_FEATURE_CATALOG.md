# Catalogo di compatibilità KeePass

Checklist delle funzioni integrate in KeePass 2.x confrontate con SQLitePass. Riferimenti principali all’[help ufficiale KeePass](https://keepass.info/help/base/), alle [funzioni](https://keepass.info/features.html), alla [finestra di inserimento voci](https://keepass.info/help/v2/entry.html), ai [placeholder e codici OTP](https://keepass.info/help/base/placeholders.html), all’[importazione ed esportazione](https://keepass.info/help/base/importexport.html), alla [sincronizzazione](https://keepass.info/help/v2/sync.html), ai [trigger](https://keepass.info/help/v2/triggers.html) e al [confronto delle edizioni](https://keepass.info/compare.html).

**Baseline verificata il 20 dicembre 2026.** Il codice di partenza è SQLitePass 1.3.1, commit locale `594ed41`. Gli incrementi del 20 dicembre aggiungono export cifrato KDBX 4.1, import KDBX 3.x e generazione stimata della qualità in bit compatibile con KeePass 2.62. La fixture di import KDBX 3.1 è stata generata da KeePass 2.62. Un export sintetico è stato aperto dallo stesso KeePass 2.62 e ha conservato password e campo personalizzato protetto. Import ed export restano parziali perché mancano verifiche su altre versioni, fixture più ricche e alcuni campi o algoritmi. La checklist descrive una funzione alla volta e non certifica la compatibilità complessiva con KeePass.

**Aggiornamento delle sequenze Auto-Type dei gruppi del 21 dicembre 2026.** WPF e Avalonia consentono di configurare un default per gruppo. Una voce con sequenza vuota eredita dal gruppo più vicino con un valore, poi dagli antenati, e infine usa il default KeePass. Le associazioni per finestra e le sequenze esplicite della voce restano prioritarie. I nuovi draft partono senza override. KDBX importa anche il default di radice e scambia i valori dei gruppi che hanno voci attive. KeePass XML importa i valori dei gruppi materializzati ed esporta la gerarchia configurata. Un gruppo di destinazione già esistente non viene riscritto. Se il valore sorgente non trova una rappresentazione nel gruppo di destinazione, viene conservato sulle sole voci importate quando non esiste un default di destinazione. I payload dei gruppi restano cifrati, il campo opzionale è omesso quando vuoto e i vault precedenti non richiedono migrazione. La suite completa passa **415 test su 415**. Rimangono gruppi vuoti durante import, modifica UI del default della radice e impostazioni avanzate dei gruppi. [Guida](../GROUP_AUTOTYPE_DEFAULTS.md) · [help KeePass](https://keepass.info/help/base/autotype.html).

**Aggiornamento della selezione tra pagine del 21 dicembre 2026.** Avalonia conserva la selezione mentre l’utente naviga tra pagine della stessa query, mostra il numero di voci selezionate e offre un comando per azzerarla. Una query diversa la cancella. Se cambia lo snapshot autenticato, le selezioni fuori dalla pagina corrente vengono scartate e le righe ancora visibili si riallineano alle revisioni ricaricate. La selezione supporta modifica batch e operazioni organizzative atomiche. WPF mostra l’elenco non paginato. La suite completa ha superato **409 test** senza modifiche al formato SQLite. [Guida e limiti](../BATCH_ENTRY_OPERATIONS.md).

**Aggiornamento dei valori predefiniti del vault del 21 dicembre 2026.** WPF e Avalonia offrono un’impostazione per il nome utente predefinito delle nuove voci. Il valore è cifrato nell’header SQLite autenticato e può essere cancellato lasciando vuoto il campo. Viene ricifrato durante la rotazione della credenziale. KDBX import/export conserva il metadato KeePass; i vault precedenti leggono una stringa vuota senza migrazione. Test Core coprono cifratura a riposo, limite di 1.024 unità UTF-16, riapertura e rotazione. Test UI verificano la modifica e la precompilazione del draft. Build Release senza avvisi o errori e suite completa superata, **412 test**. I valori predefiniti per gruppo e gli altri metadati database restano aperti. [Guida](../VAULT_DEFAULTS.md) · [help KeePass](https://keepass.info/help/v2/entry.html).

**Aggiornamento della modifica batch del 21 dicembre 2026.** WPF e Avalonia consentono di applicare titolo, nome utente, password, URL, note, tag e impostazioni Auto-Type alle voci selezionate nella pagina corrente. Ogni proprietà è applicata solo quando selezionata esplicitamente, quindi valori vuoti possono essere impostati senza sovrascrivere valori misti lasciati intatti. Gli snapshot vengono aggiunti alle sole voci realmente modificate e SQLite salva il batch con controllo delle revisioni. Campi personalizzati, scadenza, allegati e cronologia restano intatti. I test coprono rollback, persistenza dopo riapertura dello storage e interfaccia Avalonia. La build Release non ha avvisi o errori e la suite completa ha superato **408 test**. Coverlet segnala ancora U+0001 nella Cobertura, ma CI termina e individua 110 report. Il vault non cambia e non richiede migrazioni.

**Aggiornamento delle operazioni batch del 20 dicembre 2026.** La selezione multipla nelle due interfacce può spostare, cestinare, ripristinare ed eliminare permanentemente le voci visibili nella pagina corrente. Spostamento, cestinamento e ripristino controllano le revisioni e sono atomici. Una revisione obsoleta annulla l’intera operazione. Campi protetti, allegati e cronologia sono conservati. La selezione tra pagine resta mancante. La build Release e il conteggio corrente della suite sono riportati nella [README](../../README.md#recent-development-progress). Coverlet continua a segnalare U+0001 nella Cobertura, ma lo script CI termina e individua 110 report. La [guida](../BATCH_ENTRY_OPERATIONS.md) espone i limiti.

**Aggiornamento TOTP del 20 dicembre 2026.** SQLitePass legge i campi personalizzati KeePass `TimeOtp-Secret`, `TimeOtp-Secret-Hex`, `TimeOtp-Secret-Base32` e `TimeOtp-Secret-Base64`, richiede che il segreto sia protetto, genera RFC 6238 con SHA-1/SHA-256/SHA-512 e supporta `{TIMEOTP}` e la copia temporizzata del codice. Il formato del vault resta invariato. La funzione è parziale perché mancano la finestra di configurazione e anteprima OTP, la visualizzazione con timer e HOTP. Le prove automatiche verificano i vettori RFC 6238, le codifiche KeePass, la configurazione e la proiezione dati SQLite.

**Aggiornamento interfaccia OTP del 20 dicembre 2026.** La scheda dei campi personalizzati include la configurazione guidata con anteprima, codifica, algoritmo, durata e numero di cifre. La finestra del codice mostra il TOTP corrente e il conto alla rovescia, con azione di copia protetta. I test headless coprono editor, finestre, preview, copia e pulizia dei controlli. La build Release ha completato con zero avvisi o errori e la suite completa ha superato **258 test su 258**. La funzione resta parziale per HOTP, import QR/`otpauth://` e verifica dello scostamento orologio.

**Aggiornamento HOTP e URI OTP del 20 dicembre 2026.** SQLitePass accetta i segreti KeePass `HmacOtp-Secret*`, genera RFC 4226 HMAC-SHA-1 a sei cifre e incrementa `HmacOtp-Counter` nella stessa transazione che aggiorna record cifrato e revisione. Il contatore predefinito è zero. Show, copy e `{HMACOTP}` consumano ciascuno un valore, con controllo delle revisioni e rifiuto del massimo incrementabile. Il dialogo HOTP configura segreto e contatore, mostra un’anteprima non consumante e preserva gli altri campi. I wizard importano URI `otpauth://totp` e `otpauth://hotp` con controlli su duplicati, parametri sconosciuti, algoritmi, codifica, cifre, periodo e contatore. La decodifica di immagini QR resta da aggiungere. La suite copre i vettori RFC 4226, la contesa del contatore, il parser URI e l’interfaccia Avalonia. La build Release è passata con zero avvisi o errori e la suite completa ha superato **297 test su 297**.

**Aggiornamento scansione QR OTP del 20 dicembre 2026.** Entrambi i wizard TOTP e HOTP possono scegliere un’immagine locale e decodificare un solo QR con `otpauth://`. Il contenuto passa attraverso il parser rigoroso già usato per il testo. La lettura non carica immagini in rete e impone limiti di 16 MiB sul file, 8192 pixel per dimensione e 8 milioni di pixel totali. Le immagini temporanee e i buffer RGB/scala di grigi vengono azzerati dopo la lettura; il controllo URI viene pulito dopo il tentativo. Test con immagini sintetiche coprono URI TOTP e HOTP, oltre al rifiuto di immagini senza QR o con più codici. Build Release senza avvisi o errori e suite completa superata, **302 test su 302**. TOTP e HOTP restano parziali per l’assenza di un avviso verificato sullo scostamento orologio.

**Aggiornamento generatore del 20 dicembre 2026.** Il dialogo salva, carica ed elimina profili nelle preferenze locali e consente di inserire caratteri personalizzati. I profili vengono limitati, normalizzati e salvati senza modificare il vault. Test coprono persistenza, flussi UI e caratteri Unicode supplementari. Build Release senza avvisi o errori e suite completa superata, **306 test su 306**. La parità del generatore resta parziale per pattern, regole avanzate e distribuzione dei risultati sotto vincoli di classe.

**Aggiornamento campionamento del generatore del 20 dicembre 2026.** Il generatore ora campiona uniformemente tra tutte le stringhe valide per le classi selezionate. Usa conteggi esatti dei completamenti per lunghezze fino a 64 e rifiuto condizionato oltre tale soglia. I test verificano conteggi combinatori di classi sovrapposte, configurazioni sovrapposte valide, presenza delle classi, Unicode supplementare e lunghezza massima del Core. Build Release senza avvisi o errori e suite completa superata, **311 test su 311**. Pattern e regole avanzate restano incompleti.

**Aggiornamento pattern del generatore del 20 dicembre 2026.** La modalità pattern implementa tutti i placeholder elencati nella guida KeePass, escape, ripetizione, set personalizzati con esclusione tramite `^` e permutazione facoltativa. La modalità a classi può pescare dall'unione deduplicata compatibile con KeePass. Il requisito di una presenza per ogni classe resta selezionabile per conservare il comportamento preesistente. Build Release senza avvisi o errori e suite completa superata, **348 test su 348**. Restano parziali generazione automatica per nuove voci e alcune opzioni avanzate.

**Aggiornamento generazione automatica del 20 dicembre 2026.** Un profilo nominato può essere impostato per generare una password quando si apre l'editor di una nuova voce. La scelta è unica e facoltativa, persiste nelle preferenze locali ed è retrocompatibile. La password rimane nel draft e viene salvata nel vault solo con la voce. Build Release senza avvisi o errori e suite completa superata, **350 test su 350**. Restano il profilo derivato da una password precedente e alcune opzioni avanzate.

**Aggiornamento esclusione esplicita di caratteri del 20 dicembre 2026.** Un elenco persistente per profilo rimuove caratteri vietati dai set a classi, dai set personalizzati e dai pattern, con controlli per input Unicode e per configurazioni che svuotano classi o placeholder. L'help del generatore KeePass documenta questa opzione come controllo avanzato. Le passphrase, invece, sono fornite da plugin KeePass e sono fuori dal perimetro della checklist delle funzioni integrate. Build Release senza avvisi o errori e suite completa superata, **354 test su 354**.

**Aggiornamento unicità del generatore del 20 dicembre 2026.** In modalità a classi, l'opzione di unicità produce campioni uniformi senza ripetere caratteri e continua a soddisfare le classi obbligatorie, anche quando si sovrappongono. Conteggi con permutazioni e inclusione-esclusione considerano le continuazioni valide. In modalità pattern, le scelte successive escludono i caratteri usati, compresi i letterali, e le configurazioni impossibili sono rifiutate. Il vincolo è persistito nei profili e disponibile nelle lingue supportate. I test confrontano i conteggi a classi con enumerazione esaustiva, includono Unicode supplementare e verificano pattern validi e impossibili. Build Release senza avvisi o errori e suite completa superata, **358 test su 358**. Coverlet ha registrato un errore di serializzazione Cobertura sul carattere U+0001, mentre lo script CI si è concluso e ha trovato 110 report. La [README](../../README.md#recent-development-progress) riporta i dettagli. Resta il profilo derivato da una password precedente.

**Aggiornamento profilo derivato del generatore del 20 dicembre 2026.** Aprendo il generatore dall'editor di una voce con password esistente, SQLitePass propone il profilo dinamico KeePass `Deriva dalla password precedente`. Mappa i caratteri in classi ASCII, simboli, parentesi e Latin-1, preserva i caratteri non classificati come letterali e riusa la lunghezza precedente. Il pool derivato non richiede una presenza per ogni classe e non memorizza la password sorgente. Per valori Unicode supplementari SQLitePass misura la lunghezza in valori scalari. Test Core e UI controllano la mappatura, la lunghezza breve, la disponibilità del selettore e il trasferimento al draft. Build Release e suite completa sono verificati nel riepilogo di milestone in [README](../../README.md#recent-development-progress). La parità del generatore resta parziale per le caselle KeePass dedicate a spazio, trattino, trattino basso e Latin-1, l'anteprima multipla e la valutazione della qualità.

**Aggiornamento dei range del generatore del 20 dicembre 2026.** Il dialogo offre selezioni distinte per il set speciale KeePass, parentesi, trattino, trattino basso, spazio e Latin-1. Il set simboli comune precedente resta disponibile e i profili esistenti conservano la propria configurazione. Il profilo derivato usa ora le selezioni dei range, lasciando nel campo personalizzato solo i caratteri non classificati. I test verificano i confini Latin-1, l'insieme speciale KeePass, i range singoli, la derivazione e il caricamento dei nuovi valori nei profili. Build Release e suite completa sono verificati nel riepilogo di milestone in [README](../../README.md#recent-development-progress). Restano l'anteprima multipla e la valutazione della qualità KeePass.

**Aggiornamento dell'anteprima del generatore del 20 dicembre 2026.** La finestra genera cinque candidati per configurazione, permette di scegliere quale copiare o inserire nel draft e mostra la media dell'indicatore qualità. Il punteggio è la stima euristica 0–100 già usata dal prodotto. KeePass documenta una ricerca più ampia tra pattern, password popolari e sequenze. La UI avvisa di non ottimizzare la scelta in base alla stima, e l'ordinamento dei candidati resta indipendente dal punteggio. I valori di anteprima restano nello stato della finestra, senza persistenza. KeePass può mostrare fino a 50 candidati, con limite di tempo; SQLitePass usa un elenco fisso di cinque. La suite completa e i limiti sono nella [README](../../README.md#recent-development-progress) e nella [guida del generatore](../PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata). Il generatore resta parziale fino alla parità della stima e del flusso di anteprima.

**Aggiornamento della capacità di anteprima del 20 dicembre 2026.** Il generatore ora mostra fino a 50 candidati e applica il limite di tempo di 1,5 secondi dopo almeno due campioni. La generazione avviene fuori dal thread UI, con cancellazione al cambio delle opzioni e chiusura. La media considera l'intera finestra di generazione e non ordina i valori per stima. Il dialogo continua a mostrare una stima euristica, con l'algoritmo KeePass ancora mancante. Verifica e dettagli nella [README](../../README.md#recent-development-progress) e nella [guida del generatore](../PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata).

**Aggiornamento della stima qualità del 20 dicembre 2026.** Il generatore e gli editor mostrano ora la forza stimata in bit con il valutatore KeePass 2.62. L'algoritmo combina pattern di carattere, voci della lista popolare con varianti di maiuscole e sostituzioni leet, ripetizioni, sequenze numeriche e sequenze a differenza costante. I test verificano i vettori documentati da KeePass, compresi password comuni, una variante leet, ripetizioni e sequenze numeriche. La lista è locale e resta un file separato con attribuzione a Mark Burnett. Build Release senza avvisi o errori e suite completa superata, **365 test su 365**. Dettagli nella [README](../../README.md#recent-development-progress), nella [guida del generatore](../PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata) e nelle [note dei componenti terzi](../THIRD_PARTY_NOTICES.md).

## Legenda

- `[x] Completa` significa che il flusso principale è presente e verificato.
- `[~] Parziale` significa che esiste una parte utile, ma mancano capacità o verifiche per la parità.
- `[ ] Mancante` significa che non è stata trovata un’implementazione nel prodotto.
- `[—] Fuori ambito` significa che la voce dipende da un’estensione o da un servizio terzo specifico non distribuito con KeePass.

La verifica è stata fatta su sorgenti, test, documentazione e release notes. I riferimenti di progetto e i criteri di completamento sono nella [matrice tecnica e scaletta](KEEPASS_PARITY.md). Le prove automatiche e native non sono equivalenti.

## Riepilogo dell’audit

Le 48 unità tracciate si distribuiscono in **15 complete, 21 parziali, 11 mancanti e 1 fuori ambito**. Il conteggio non pesa la complessità delle funzioni e non rappresenta una percentuale di parità.

| Area | Complete | Parziali | Mancanti | Fuori ambito | Totale |
| --- | ---: | ---: | ---: | ---: | ---: |
| Database e protezione | 4 | 3 | 2 | 0 | 9 |
| Voci, gruppi e organizzazione | 4 | 5 | 0 | 0 | 9 |
| Navigazione e uso quotidiano | 2 | 3 | 2 | 0 | 7 |
| Password, codici e Auto-Type | 1 | 4 | 3 | 0 | 8 |
| Importazione, esportazione e portabilità | 2 | 5 | 1 | 0 | 8 |
| Configurazione, automazione ed estensioni | 2 | 1 | 3 | 1 | 7 |

## Database e protezione

- [x] **Completa** — Creazione e apertura di un vault protetto da credenziali con verifica autenticata dei dati.
- [x] **Completa** — Protezione tramite password principale, file chiave e file chiave senza password.
- [~] **Parziale** — Configurazione della derivazione della chiave. Il formato contiene parametri Argon2id, mentre scelta e calibrazione dall’interfaccia sono da completare.
- [x] **Completa** — Rilevamento di alterazioni e stato protetto in caso di errori d’integrità.
- [x] **Completa** — Backup verificati, rotazione, snapshot atomici e recupero verso una nuova destinazione.
- [~] **Parziale** — Impostazioni specifiche del database. Sono presenti nome, impostazioni di sicurezza, preferenze per vault e nome utente predefinito per nuove voci. Mancano descrizione, default Auto-Type modificabile per il gruppo radice e opzioni di manutenzione equivalenti a KeePass.
- [~] **Parziale** — Gestione dei database recenti e passaggio tra vault. SQLitePass gestisce un vault attivo per volta.
- [ ] **Mancante** — Sincronizzazione di modifiche tra copie e risoluzione dei conflitti a livello di voce.
- [ ] **Mancante** — Apertura e salvataggio del vault direttamente tramite URL o protocolli remoti.

## Voci, gruppi e organizzazione

- [x] **Completa** — Voci con titolo, nome utente, password, URL, note, date e sequenza Auto-Type.
- [x] **Completa** — Campi personalizzati, allegati e scadenza delle credenziali.
- [x] **Completa** — Gruppi annidati, riordino, spostamento e operazioni sulle voci.
- [x] **Completa** — Cestino con ripristino e svuotamento.
- [~] **Parziale** — Cronologia della voce e ripristino di revisioni. Esiste una scheda dedicata, mentre limiti e politiche di conservazione non equivalgono alle opzioni KeePass.
- [~] **Parziale** — Tag, icone e identificazione visiva. I tag sono conservati e filtrabili, e i gruppi possono impostare una sequenza Auto-Type ereditata dalle voci. Icone personalizzate e altre proprietà avanzate di gruppo non sono disponibili.
- [~] **Parziale** — Gruppo cifrato di modelli, selezione nelle due interfacce e draft indipendente. KDBX e XML conservano il gruppo, anche vuoto, nell’import e nell’export. Restano valori predefiniti e verifica indipendente con KeePass. [Guida](../ENTRY_TEMPLATES.md).
- [~] **Parziale** — Protezione selezionabile dei campi personalizzati. Manca la configurazione equivalente per i campi standard e per gli altri oggetti.
- [~] **Parziale** — Selezione multipla tra pagine in Avalonia, selezione completa dell’elenco non paginato in WPF, modifica batch dei campi standard e impostazioni Auto-Type, con applicazione esplicita, cronologia e controllo delle revisioni. Restano modifica batch di campi personalizzati, scadenza, icone, associazioni e altre proprietà. [Guida e limiti](../BATCH_ENTRY_OPERATIONS.md).

## Navigazione e uso quotidiano

- [x] **Completa** — Elenco paginato, ordinamento, colonne configurabili e larghezze salvate per vault.
- [~] **Parziale** — Ricerca globale e avanzata con campi selezionabili, termini, esclusioni, regex limitate, maiuscole e ambito del gruppo. Password e valori protetti richiedono selezione esplicita. Scadenza, cestino e tag si combinano con la ricerca. Restano profili, XPath, storico e contenuto degli allegati. [Limiti](../ADVANCED_SEARCH.md).
- [x] **Completa** — Copia protetta di credenziali e apertura dell’URL della voce.
- [~] **Parziale** — Clipboard multi-campo, limitazioni e pulizia temporizzata. Le protezioni sono estese, ma modalità e impostazioni non coprono tutte le azioni KeePass.
- [ ] **Mancante** — Trascinamento di campi delle voci verso applicazioni esterne.
- [ ] **Mancante** — Stampa di voci, gruppi e database in modalità tabellare o dettagliata.
- [~] **Parziale** — Lingue e accessibilità. Sono presenti cinque lingue e supporto desktop Windows/Linux. La matrice di accessibilità, scorciatoie e localizzazioni non è completa.

## Password, codici e Auto-Type

- [~] **Parziale** — Generatore con classi, set deduplicati, profili, campionamento uniforme a classi, pattern KeePass, generazione facoltativa per nuove voci, caratteri esclusi, unicità, range KeePass, profilo derivato, anteprima temporizzata fino a 50 candidati e stima in bit compatibile con KeePass 2.62 fino a 256 unità UTF-16. Restano da estendere in modo responsivo le stime per stringhe più lunghe. Le passphrase dei plugin KeePass restano fuori ambito.
- [x] **Completa** — Indicazione della qualità della password su richiesta nell’interfaccia Avalonia.
- [~] **Parziale** — Auto-Type con sequenza configurabile, ereditarietà dei default di gruppo, campi personalizzati, associazioni ordinate per finestra, selezione filtrabile tra più corrispondenze e conferma esplicita. Restano espansione dei filtri, modifica del default di radice e copertura completa dei placeholder KeePass. [Limiti](../AUTOTYPE_ASSOCIATIONS.md) · [default di gruppo](../GROUP_AUTOTYPE_DEFAULTS.md).
- [~] **Parziale** — Invocazione globale di Auto-Type. Il collegamento è disponibile nell’esperienza Windows. Il comportamento multipiattaforma e la ricerca fra più vault richiedono parità aggiuntiva.
- [ ] **Mancante** — Offuscamento Auto-Type a due canali.
- [~] **Parziale** — TOTP RFC 6238 e HOTP RFC 4226 tramite campi KeePass protetti, configurazione guidata con anteprima, URI incollati o letti da immagine QR locale, display, copia e placeholder `{TIMEOTP}`/`{HMACOTP}`. Resta un avviso verificato per lo scostamento orologio.
- [ ] **Mancante** — Integrazione browser con riempimento diretto e associazione verificabile all’origine.
- [ ] **Mancante** — Sostituzioni URL configurabili, variabili e sistema di placeholder compatibile con KeePass.

## Importazione, esportazione e portabilità

- [~] **Parziale** — Importazione read-only KDBX 3.x e 4.0/4.1 in un vault nuovo con report, staging e gestione delle cancellazioni. Fixture KeePass 2.62 per KDBX 3.1 e 4.0. Restano proprietà e algoritmi non coperti.
- [~] **Parziale** — Esportazione KDBX 4.1 cifrata da password/file chiave. Round-trip testato con il lettore incluso e un export sintetico aperto da KeePass 2.62. Mancano prove con più versioni e set dati più ampi.
- [~] **Parziale** — Importazione KeePass CSV, CSV generico configurabile, Bitwarden JSON e CSV browser. Il CSV generico supporta codifica, separatori, qualificatori, escape e mappatura con anteprima mascherata. Restano gli altri formati integrati in KeePass.
- [~] **Parziale** — Esportazione CSV KeePass. Il flusso è atomico e protetto da conferma, ma non include allegati e storico e offre poche opzioni di selezione e campi.
- [~] **Parziale** — Import/export KeePass 2.x XML in chiaro. Importa ed esporta percorsi, campi, tag, icone standard, date, allegati, fino a 50 elementi di cronologia, associazioni Auto-Type e default di gruppo per i percorsi materializzati. Applica limiti e staging atomico; il parser rifiuta valori cifrati dal flusso interno KDBX e disattiva DTD/entità esterne. Restano XML KeePass 1.x, import/export HTML, TXT e altri formati general-purpose. Gruppi vuoti, impostazioni di gruppo non mappate, icone personalizzate, cestino e dati cancellati non sono conservati.
- [ ] **Mancante** — Libreria di adapter per la copertura degli ulteriori formati di importazione documentati da KeePass.
- [x] **Completa** — Distribuzione desktop Windows x64 e Linux x64 con aggiornamenti autenticati.
- [x] **Completa** — Trasferimento del vault ad applicazione chiusa tra installazioni Windows/Linux. Le copie a caldo e la sincronizzazione hanno requisiti aggiuntivi per WAL, checkpoint, backup e lock.

## Configurazione, automazione ed estensioni

- [x] **Completa** — Preferenze persistenti per sessione e interfaccia, con temi e impostazioni per vault.
- [x] **Completa** — Auto-lock, lock della sessione e impostazioni amministrative facoltative per limitare export e Auto-Type.
- [~] **Parziale** — Protezione dalla cattura dello schermo. È implementata come protezione best-effort su Windows e non ha un equivalente Linux.
- [ ] **Mancante** — Architettura pubblica per plugin.
- [ ] **Mancante** — Sistema di trigger evento-condizione-azione e automazioni configurabili.
- [ ] **Mancante** — API o interfaccia a riga di comando documentata per automazioni esterne.
- [—] **Fuori ambito** — Compatibilità con ogni plugin di terze parti KeePass e con i servizi specifici offerti da quei plugin. Non è un obiettivo misurabile del pacchetto base.
