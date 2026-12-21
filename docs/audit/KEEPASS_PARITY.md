# Parità KeePass e scaletta di SQLitePass

Questo documento misura il divario tra KeePass 2.x e SQLitePass e propone un percorso incrementale. La checklist atomica è nel [catalogo KeePass](KEEPASS_FEATURE_CATALOG.md). La precedente [roadmap di hardening e migrazione](KEEPASS_GAP_ROADMAP.md) conserva la cronologia degli interventi di sicurezza e dell’import KDBX.

## Baseline verificata

Audit del 20 dicembre 2026, versione SQLitePass 1.3.1, commit locale `594ed41`. La solution Release è stata compilata con SDK .NET 10.0.404 senza avvisi o errori. Dopo `dotnet restore SQLitePass.slnx --locked-mode`, la suite `SQLitePass.Tests` ha superato **232 test su 232**. La prima esecuzione senza restore ha usato asset Avalonia preesistenti non allineati e si è fermata con CS1705. Il restore vincolato ha risolto il problema senza modifiche al codice.

La working copy era tre commit dietro `origin/main` dopo il fetch. I commit remoti rilevati riguardano il workflow CodeQL e il file FUNDING. Questa baseline descrive il codice applicativo locale 1.3.1. I test automatizzati Windows non verificano da soli ogni comportamento nativo Linux, l’interazione con i provider di clipboard, l’accessibilità o l’interoperabilità di ogni file KeePass.

Aggiornamento del 20 dicembre 2026: l’export cifrato KDBX 4.1 è disponibile nel Core e nel menu File. Conserva gruppi e voci, campi personalizzati protetti, allegati, cronologia e cestino. Accetta password, file chiave o entrambi, conferma la password, applica staging e pubblicazione atomica e lascia invariato il formato SQLite. Rifiuta payload cifrati sorgente oltre 128 MiB prima di materializzare le voci, limita la stima del contenuto a 96 MiB e il file prodotto a 128 MiB. I test coprono round-trip, chiave soltanto, contenuto cifrato, cancellazione e protezione del sorgente. L’identificatore Argon2id è stato corretto secondo la specifica KDBX. KeePass 2.62 ha aperto un export sintetico e recuperato password e campo personalizzato protetto.

Incremento del 20 dicembre 2026: il generatore salva, carica ed elimina profili nominati nelle preferenze locali, con caratteri personalizzati configurabili fino a 256 unità UTF-16. La normalizzazione limita i profili a 50, rimuove nomi duplicati senza distinzione tra maiuscole e minuscole e scarta impostazioni malformate. Il file del vault e il suo schema restano invariati. Test di persistenza e test UI verificano caricamento, salvataggio, eliminazione e caratteri personalizzati, inclusi caratteri Unicode supplementari. Restano pattern e regole avanzate, e il campionamento vincolato non ha ancora una dimostrazione di uniformità. Build Release senza avvisi o errori e suite completa superata, **306 test su 306**.

Secondo incremento del 20 dicembre 2026: il generatore applica i requisiti delle classi senza il bias introdotto dai caratteri inseriti obbligatoriamente prima del riempimento. Per lunghezze 6–64 calcola con conteggi interi i completamenti validi e campiona in proporzione. Per lunghezze Core 65–1024 campiona stringhe uniformi dal pool e rifiuta quelle incomplete. Entrambi i metodi producono una distribuzione uniforme condizionata alla presenza di tutte le classi selezionate; gli insiemi sovrapposti possono essere soddisfatti da uno stesso carattere. Test combinatori verificano i conteggi per insiemi sovrapposti, configurazioni sovrapposte valide, presenza delle classi e lunghezze massime. Restano pattern avanzati e regole personalizzate. Build Release senza avvisi o errori e suite completa superata, **311 test su 311**.

Terzo incremento del 20 dicembre 2026: la modalità pattern supporta i placeholder KeePass `a A U d h H l L u v V Z c C z p b s S x`, escape, ripetizioni, set personalizzati con rimozioni tramite `^` e permutazione casuale facoltativa. La modalità a classi può campionare dall'unione deduplicata in stile KeePass oppure mantenere il requisito legacy di una presenza per ogni classe selezionata. I profili persistono entrambi gli stili e i pattern. I test coprono le classi di caratteri documentate, le regole del parser, i limiti e il ciclo UI di salvataggio/caricamento. Restano generazione automatica delle nuove voci, profilo derivato da password precedente e alcuni controlli avanzati. Build Release senza avvisi o errori e suite completa superata, **348 test su 348**.

Quarto incremento del 20 dicembre 2026: un profilo nominato può essere marcato come profilo per le nuove voci. All'apertura di una voce nuova il generatore crea la password nel draft, che viene salvata solo se l'utente salva la voce. È possibile avere un solo profilo automatico, la selezione è disattivata per impostazione iniziale e le vecchie preferenze restano leggibili. La suite completa ha superato **350 test su 350** dopo build Release senza avvisi o errori. Restano il profilo derivato da password precedente e alcuni controlli avanzati del generatore.

Quinto incremento del 20 dicembre 2026: i profili possono escludere fino a 256 unità UTF-16, validate come Unicode. Il generatore applica le esclusioni ai pool a classi, ai set personalizzati e ai placeholder pattern, rifiuta i letterali esclusi e segnala insiemi vuoti per classe richiesta. La documentazione è stata corretta: la guida KeePass descrive questa opzione avanzata integrata, mentre le passphrase sono offerte da plugin e restano fuori dal confronto delle 48 funzioni integrate. Build Release senza avvisi o errori e suite completa superata, **354 test su 354**. Restano il profilo derivato e l'unicità dei caratteri.

Sesto incremento del 20 dicembre 2026: il generatore può impedire che un carattere compaia più di una volta. In modalità a classi usa conteggi esatti delle permutazioni e inclusione-esclusione per conservare un campionamento uniforme tra le password univoche che soddisfano le classi selezionate. Nei pattern esclude dalle scelte successive i caratteri già utilizzati, compresi i letterali, seguendo il comportamento KeePass. Le configurazioni che esauriscono le scelte vengono rifiutate. La lunghezza a classi non può superare il numero di caratteri distinti disponibili. Test esaustivi verificano conteggi per insiemi sovrapposti, e altri casi coprono unicità, caratteri supplementari, pattern, profili e input impossibili. Il vault e il suo schema restano invariati. Build Release senza avvisi o errori e suite completa superata, **358 test su 358**. Il test runner e lo script CI sono terminati con esito positivo, mentre Coverlet ha segnalato un errore di serializzazione Cobertura sul carattere U+0001. [Dettagli della verifica](../../README.md#recent-development-progress).

Settimo incremento del 20 dicembre 2026: l'editor della voce passa la password corrente al generatore. Quando è non vuota, il selettore offre e inizialmente usa la meta-opzione KeePass `Deriva dalla password precedente`. Le lettere e cifre abilitano gli insiemi corrispondenti, simboli, parentesi e Latin-1 seguono i set KeePass, mentre spazio, trattino, trattino basso e caratteri non classificati restano letterali. La selezione non salva la password sorgente. L'opzione generata entra nel draft solo con l'accettazione dell'utente. La lunghezza è misurata in valori scalari Unicode, quindi i caratteri supplementari occupano una posizione ciascuno, in differenza dal conteggio UTF-16 di KeePass. Il vault e il suo schema restano invariati. Build Release senza avvisi o errori e suite completa superata, **361 test su 361**. Coverlet ha segnalato un errore di serializzazione Cobertura sul carattere U+0001, ma lo script CI si è concluso e ha trovato 110 report. [Dettagli della verifica](../../README.md#recent-development-progress). Restano le caselle dedicate per ogni range, l'anteprima multipla e la valutazione della qualità.

Ottavo incremento del 20 dicembre 2026: il generatore distingue i range KeePass per set speciale, parentesi, trattino, trattino basso, spazio e Latin-1. Il set di simboli preesistente resta separato, così i profili salvati prima di questo incremento conservano il comportamento. Il profilo derivato imposta le nuove opzioni di range e tiene i caratteri fuori dalle categorie nel set personalizzato. I profili persistenti continuano a essere preferenze locali, non cambiano il vault. Build Release senza avvisi o errori e suite completa superata, **362 test su 362**. Coverlet ha segnalato un errore di serializzazione Cobertura sul carattere U+0001, ma lo script CI si è concluso e ha trovato 110 report. La [README](../../README.md#recent-development-progress) riporta i dettagli. Restano l'anteprima multipla e la valutazione della qualità KeePass.

Il secondo incremento aggiunge import read-only KDBX 3.x riutilizzando il lettore esistente. Applica un limite di 20 milioni di round ad AES-KDF, verifica gli indici dei blocchi hash e limita a 128 MiB il binary pool dopo la decompressione. Test sintetici verificano l’import in un nuovo vault con allegato, credenziali errate e KDF oltre il limite. Una fixture cifrata creata dal writer KeePass 2.62 verifica un database KDBX 3.1 indipendente. L’import KDBX 3 e KDBX 4 resta parziale per proprietà e algoritmi non supportati. Le prove sull’export si limitano ancora a una versione KeePass e a un set sintetico. La solution Release ha superato **239 test su 239**.

Il terzo incremento implementa il nucleo TOTP compatibile con KeePass. Il generatore usa i campi `TimeOtp-*` definiti nella documentazione KeePass, accetta solo un segreto impostato come protetto e supporta le codifiche UTF-8, HEX, Base32 e Base64, gli algoritmi HMAC-SHA-1/256/512, durata e lunghezza configurabili. `{TIMEOTP}` genera il codice durante Auto-Type; il menu della voce lo copia usando la pulizia temporizzata già applicata alla clipboard. Lo storage legge una proiezione contenente solo identificativi, revisione e campi personalizzati, senza caricare password, allegati o storico, e rifiuta revisioni cambiate e voci nel cestino. Nessuna migrazione o modifica al formato del vault è richiesta. Vettori RFC 6238 e test d’integrazione controllano la generazione e il percorso SQLite. Il quarto incremento aggiunge una configurazione TOTP guidata con anteprima, visualizzazione e conto alla rovescia. Il quinto implementa RFC 4226, `{HMACOTP}`, azioni show/copy e incremento atomico del contatore insieme alla revisione cifrata. Lo storage deve materializzare temporaneamente la voce completa perché ogni record SQLite è cifrato come un payload autenticato unico. Un test concorrente verifica che due richieste sulla stessa revisione consumino un solo contatore. Il sesto aggiunge il dialogo di configurazione HOTP con anteprima non consumante e conservazione dei campi TOTP ed estranei. Il settimo importa URI `otpauth://totp` e `otpauth://hotp` con validazione rigorosa dei parametri e senza modificare titolo o issuer della voce. L’ottavo decodifica in locale file QR con limiti di dimensione e accetta un solo QR, quindi riutilizza il parser URI esistente senza migrare il vault. La verifica automatica copre immagini QR sintetiche TOTP e HOTP, il rifiuto di immagini senza QR o con più codici e i limiti di payload. Build Release senza avvisi o errori e suite completa superata, **302 test su 302**. I flussi OTP restano parziali per l’assenza di un avviso verificato sullo scostamento orologio.

Nono incremento del 20 dicembre 2026: il dialogo genera cinque anteprime indipendenti per ogni configurazione, aggiorna password selezionata e azioni di copia/uso e mostra la media delle stime. Non ordina né filtra i risultati in base al punteggio. I valori sono mantenuti solo nella finestra e i controlli vengono svuotati quando si chiude. La stima resta l'euristica 0–100 preesistente e non replica il valutatore KeePass, che cerca combinazioni di pattern, password popolari e sequenze. Il codice KeePass mostra fino a 50 candidati e limita il tempo di anteprima; SQLitePass ha per ora una lista fissa a cinque valori. Il vault non cambia. Build Release senza avvisi o errori e suite completa superata, **363 test su 363**. Coverlet ha segnalato un errore di serializzazione Cobertura sul carattere U+0001, mentre lo script CI si è concluso e ha trovato 110 report. La [README](../../README.md#recent-development-progress) e la [guida del generatore](../PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata) riportano limiti e dettagli. La valutazione della qualità KeePass resta da implementare.

Decimo incremento del 20 dicembre 2026: il limite fisso dell'anteprima sale da cinque a 50 valori visualizzati, allineandosi al massimo KeePass. Il generatore esegue il lavoro fuori dal thread UI, si ferma dopo 1,5 secondi quando ha prodotto almeno due campioni e annulla i calcoli ormai superati da nuove opzioni o dalla chiusura. La qualità media usa tutti i campioni generati nell'intervallo, anche quelli oltre i 50 valori mostrati. La stima individuale e la media restano euristiche 0–100, quindi la qualità KeePass resta un obiettivo aperto. Il vault non cambia. Build Release senza avvisi o errori e suite completa superata, **364 test su 364**. Coverlet ha segnalato l'errore Cobertura su U+0001, ma lo script CI è terminato e ha trovato 110 report. Dettagli nella [README](../../README.md#recent-development-progress) e nella [guida del generatore](../PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata).

Undicesimo incremento del 20 dicembre 2026: il generatore, la modifica delle voci e il cambio della master password mostrano la forza stimata in bit con l'algoritmo KeePass 2.62. Il valutatore riconosce pattern, password popolari con variazioni di maiuscole e leet, ripetizioni, sequenze numeriche e sequenze a differenza costante. I test confrontano i valori con esempi pubblicati da KeePass. Per contenere il lavoro sincrono durante la modifica dei campi, le stime SQLitePass si fermano a 256 unità UTF-16. Candidati più lunghi restano generabili ma non mostrano stima o media, quindi il generatore resta parziale per questa differenza. Il sorgente KeePass conserva la licenza GPL-2.0-or-later e la lista di Mark Burnett è distribuita come file separato CC BY-SA 3.0 con attribuzione. Build Release senza avvisi o errori e suite completa superata, **365 test su 365**. Il vault non cambia. Dettagli nella [README](../../README.md#recent-development-progress), nella [guida del generatore](../PASSWORD_GENERATOR.md#anteprima-e-qualità-stimata) e nelle [note dei componenti terzi](../THIRD_PARTY_NOTICES.md).

Dodicesimo incremento del 20 dicembre 2026: il menu File in WPF e Avalonia importa XML KeePass 2.x in chiaro nella cartella selezionata. Conserva percorsi dei gruppi, campi standard e personalizzati, tag, icone standard delle voci, date, allegati, fino a 50 revisioni storiche e la sequenza Auto-Type predefinita senza cambiare il formato SQLite. Il parser applica limiti di 32 MiB al file, 100.000 voci, 10.000 gruppi, 63 livelli e 64 MiB di allegati materializzati. DTD ed entità esterne sono disabilitate; UTF-8 è obbligatorio e i valori cifrati da un flusso interno KDBX vengono rifiutati. La fixture di test è stata prodotta dal provider XML KeePass 2.61.1 e contiene solo dati sintetici. Non c’è ancora l’export XML. L’import ignora gruppi vuoti, proprietà dei gruppi, icone personalizzate, associazioni Auto-Type, oggetti cancellati e storico oltre gli ultimi 50 elementi. L’XML in chiaro richiede conservazione sicura e cancellazione sicura dopo l’import. La build Release non ha avvisi o errori e la suite passa con 375 test. Coverlet segnala ancora un problema di serializzazione Cobertura per U+0001, ma lo script CI termina correttamente e trova 110 report. XML passa da mancante a parziale; l’export XML e gli altri formati general-purpose restano aperti.

Tredicesimo incremento del 20 dicembre 2026: il menu File in WPF e Avalonia esporta XML KeePass 2.x delle voci attive con gerarchia, campi, tag, date, allegati, fino a 50 revisioni e sequenza Auto-Type predefinita. Il cestino e i suoi discendenti sono esclusi. L’output è in chiaro e la UI chiede conferma, raccomandando KDBX cifrato per trasferimenti protetti. Il writer usa un file temporaneo privato e pubblicazione atomica con limite di 32 MiB. Testano round-trip, annullamento, limiti e conservazione della destinazione in caso di errore. KeePass 2.61.1 ha importato un export sintetico recuperando password, campo protetto, allegato e cronologia. Build Release senza avvisi o errori e **379 test su 379**. Coverlet segnala ancora U+0001, mentre CI termina e trova 110 report. Restano XML KeePass 1.x e gli altri formati general-purpose.

Quattordicesimo incremento del 20 dicembre 2026: il menu File offre un importatore CSV generico con suggerimenti di codifica e sintassi, separatori e qualificatori configurabili, escape con barra inversa e associazione delle colonne. L’anteprima maschera i valori per impostazione iniziale. Il file viene verificato tramite impronta prima dell’importazione. I campi personalizzati sono protetti e i percorsi dei gruppi vengono mappati sotto la cartella selezionata. Il vault resta nel formato SQLite esistente. Build Release senza avvisi o errori e **385 test su 385**. Coverlet segnala ancora U+0001, mentre CI termina e trova 110 report. Dettagli e limiti nella [guida CSV](../GENERIC_CSV.md).

Una verifica Windows ha rilevato una gara tra l’avvio dell’interfaccia, che modifica la preferenza globale del logger, e il test del logger. Il test ora usa un processo separato con directory temporanea sintetica e conserva le verifiche di livello e riservatezza. La suite locale completa passa con 385 test.

## Sintesi dello stato

Diciannovesimo incremento del 20 dicembre 2026: le interfacce WPF e Avalonia supportano selezione multipla nella pagina corrente per spostare, cestinare, ripristinare ed eliminare definitivamente le voci selezionate. SQLite controlla tutte le revisioni e applica spostamento, cestinamento e ripristino in una transazione unica. Un conflitto annulla l’intero batch. La selezione disabilita le azioni riservate alla singola voce e chiede conferma per cestinamento ed eliminazione permanente. I test verificano il rollback, la conservazione di campi protetti e allegati e il flusso desktop completo. Il vault non cambia e non serve una migrazione. Build Release senza avvisi o errori e **403 test su 403**. Coverlet segnala U+0001 nella serializzazione Cobertura, mentre lo script CI termina e trova 110 report. La [guida](../BATCH_ENTRY_OPERATIONS.md) descrive i limiti. Restano modifica batch e selezione tra pagine.

Diciottesimo incremento del 20 dicembre 2026: un gruppo cifrato per vault identifica i modelli di voce. WPF e Avalonia aprono un draft indipendente con nuove identità e senza cronologia. KDBX e XML conservano il riferimento anche per gruppi vuoti e l’import avvisa prima di sostituire la designazione. KeePass 2.62.1 ha aperto un export sintetico e risolto il riferimento al gruppo. Build Release senza avvisi o errori e **401 test su 401**. Coverlet segnala U+0001 nella serializzazione Cobertura, mentre lo script CI termina e trova 110 report. [Guida e limiti](../ENTRY_TEMPLATES.md).

Diciassettesimo incremento del 20 dicembre 2026: quando Auto-Type trova più voci, il dialogo consente di filtrare e scegliere esplicitamente tra un massimo di 100 candidati. Mostra titolo, nome utente e identificatore, senza password o sequenze. La conferma della destinazione e la verifica della revisione restano attive. Oltre il limite occorre avviare Auto-Type dalla voce selezionata. Build Release senza avvisi o errori e **395 test su 395**. Coverlet segnala U+0001, mentre lo script CI termina e trova 110 report. [Guida](../AUTOTYPE_ASSOCIATIONS.md).

Sedicesimo incremento del 20 dicembre 2026: Auto-Type supporta associazioni ordinate per titolo finestra, wildcard e regex limitate. WPF e Avalonia consentono di modificarle, e KDBX/XML ne conservano i dati supportati. La sequenza effettiva viene risolta sulla finestra confermata. KeePass 2.61.1 ha aperto e risalvato un KDBX sintetico con associazione, poi importato da SQLitePass. Build Release senza avvisi o errori e **392 test su 392**. Coverlet segnala U+0001 nella serializzazione Cobertura, mentre lo script CI termina e trova 110 report. Restano selezione tra più voci, segnaposto nei filtri e offuscamento a due canali. [Guida e limiti](../AUTOTYPE_ASSOCIATIONS.md).

Quindicesimo incremento del 20 dicembre 2026: la ricerca avanzata seleziona campi, ambito, modalità semplice o regex e sensibilità alle maiuscole. I termini semplici supportano frasi ed esclusioni. I campi protetti richiedono selezione esplicita. I risultati paginati non conservano i valori personalizzati cercati e i cursori sono legati alla query con HMAC effimero. I profili persistenti, XPath e la ricerca nello storico o negli allegati restano aperti. Build Release senza avvisi o errori e **388 test su 388**. Coverlet segnala U+0001 nella serializzazione Cobertura, mentre lo script CI termina e trova 110 report. [Guida e limiti](../ADVANCED_SEARCH.md).

SQLitePass possiede già fondamenta solide per sicurezza, recupero, sessione, gruppi, allegati, campi personalizzati, ricerca di base e migrazione KDBX 3/4. Le lacune che impediscono la parità sono principalmente trasferimento completo e bidirezionale, automazioni KeePass avanzate, funzioni di produttività e accesso multiplo ai database.

| Area | Stato osservato | Principali lacune |
| --- | --- | --- |
| Sicurezza del vault e recupero | Ampia copertura, con limiti documentati | Interfaccia per KDF e impostazioni database più estese |
| Voci, gruppi e cronologia | Ampia copertura, modelli di voce e operazioni batch per le voci selezionate | Valori predefiniti, modifica batch, selezione tra pagine, metadati avanzati, icone personalizzate, manutenzione configurabile dello storico |
| Ricerca e trasferimento credenziali | Copertura di base buona | Ricerca avanzata, copia di più campi e drag-and-drop verso altre applicazioni |
| Generatore e Auto-Type | Copertura parziale | Valutazione della qualità KeePass, associazioni di finestra, altri placeholder, offuscamento a due canali e avviso verificato sullo scostamento orologio |
| Interoperabilità | Import KDBX 3/4, export KDBX 4.1, XML KeePass 2.x in ingresso e uscita e alcuni CSV/JSON | Verifiche più ampie con KeePass, XML 1.x, HTML/TXT, formati import aggiuntivi e stampa |
| Database e più postazioni | Vault SQLite locale con backup atomici | Tab multipli, rilevamento modifiche esterne, merge e sync per oggetto |
| Estensioni e automazione | Non implementate | Plugin API, trigger, scripting e CLI pubblica |
| Desktop | Windows x64 e Linux x64, cinque lingue | Accessibilità e verifica piattaforma più ampie, protezione cattura Linux |

Conteggio delle voci atomiche del catalogo, senza pesi per complessità o impatto.

| Area | Complete | Parziali | Mancanti | Fuori ambito | Totale |
| --- | ---: | ---: | ---: | ---: | ---: |
| Database e protezione | 4 | 3 | 2 | 0 | 9 |
| Voci, gruppi e organizzazione | 4 | 5 | 0 | 0 | 9 |
| Navigazione e uso quotidiano | 2 | 3 | 2 | 0 | 7 |
| Password, codici e Auto-Type | 1 | 4 | 3 | 0 | 8 |
| Importazione, esportazione e portabilità | 2 | 5 | 1 | 0 | 8 |
| Configurazione, automazione ed estensioni | 2 | 1 | 3 | 1 | 7 |
| **Totale** | **15** | **21** | **11** | **1** | **48** |

## Matrice tecnica

| Funzione KeePass | Implementazione SQLitePass | Divario e criterio per dichiarare la parità |
| --- | --- | --- |
| Database cifrato, master key e file chiave | Vault Format 2, AES-256-GCM, Argon2id, chiave composta e manifest autenticato. Ci sono test di apertura, modifica credenziali e integrità. | Esporre opzioni sicure di derivazione e proprietà del database senza indebolire i default. Verificare che upgrade, backup e recupero preservino le impostazioni. |
| Più file aperti, accesso remoto e sincronizzazione | Un vault attivo alla volta, lock file e storage SQLite. Backup e restore usano staging e snapshot verificati. La guida raccomanda file system locale. | Aggiungere gestione multi-vault e sincronizzazione solo dopo un disegno di merge per ID e revisione. Copiare direttamente un file SQLite attivo non è un protocollo di sync. Checkpoint, WAL, lock, crash e conflitti devono avere test dedicati. |
| Voci e gruppi | Voci, gruppi annidati, modifica, copia, spostamento, ordinamento, cestino e scadenza. | Aggiungere proprietà mancanti e garantire migrazioni additive del payload cifrato. Nessun campo importato deve essere perso in silenzio. |
| Campi personalizzati, allegati e storico | Campi personalizzati, protezione selezionabile dei campi personalizzati, allegati cifrati, cronologia e ripristino sono presenti con caricamento differito. | Aggiungere protezione equivalente per i campi standard, limiti e impostazioni di mantenimento della cronologia e trattamento dei conflitti. Confrontare round-trip di allegati e storico con KDBX. |
| Modelli, tag, icone e colori | Tag e filtro esatto disponibili. Modello voce e gruppo usa indice icona. | Modelli di voce, gruppi di modelli, set icone personalizzate e colori/descrizioni richiedono modello, editor, import e export coerenti. |
| Elenco, filtri e ricerca | Paging, ordinamento, ricerca per campo, termini, esclusioni, regex limitate, ambito, maiuscole, scadenza, cestino e tag. | Aggiungere profili, valutare XPath e ricerca su storico/allegati. Verificare prestazioni su vault grandi. |
| Generatore password | Classi, range KeePass, profili, pattern KeePass, campionamento uniforme a classi, generazione facoltativa per nuove voci, esclusioni esplicite, vincolo di unicità, profilo derivato dalla password precedente, anteprima temporizzata fino a 50 candidati e valutazione qualità in bit compatibile con KeePass 2.62 fino a 256 unità UTF-16. Il set simboli storico è mantenuto separato per compatibilità. | Estendere in modo responsivo le stime per stringhe più lunghe. Le passphrase dei plugin KeePass restano fuori ambito. |
| Auto-Type | Sequenza per voce, campi utente/password/personalizzati, associazioni ordinate per titolo finestra, selezione di match multipli, controllo processo/titolo, conferma e annullamento su variazione del focus. | Espandere token e filtri, configurazione dei ritardi e scorciatoie multipiattaforma. Le nuove funzioni devono rispettare l’attuale conferma. |
| Browser e placeholder | L’Auto-Type desktop non autentica l’origine di una pagina. Il disegno browser è stato valutato, l’estensione non esiste. | Realizzare un’estensione separata con permessi temporanei, origine esatta, recheck, native messaging limitato e senza auto-submit. Valutare Chrome/Edge e poi le altre piattaforme. Implementare placeholder solo con una specifica versionata. |
| OTP | TOTP RFC 6238 e HOTP RFC 4226, campi KeePass protetti, wizard TOTP/HOTP, preview, URI incollati o letti da un’immagine QR locale, display, copia, Auto-Type e contatore SQLite atomico. | Aggiungere indicazione verificata dello scostamento orologio. Mantenere la seed fuori da griglia e log. |
| Clipboard e drag-and-drop | Copia password/utente con scadenza e controlli specifici di Windows e Linux. | Aggiungere selezione esplicita dei campi da copiare e modalità drag-and-drop soltanto dopo analisi delle copie trattenute da OS e applicazioni destinatarie. |
| Import KDBX | Import read-only KDBX 3.x e 4.0/4.1 in un vault nuovo, report e staging. Fixture KeePass 2.62 per KDBX 3.1 e 4.0. | Coprire algoritmi e proprietà residue, associazioni, icone e impostazioni. Testare più produttori, dati non supportati, allegati/storico e limiti KDF. |
| Export e backup interoperabili | CSV KeePass atomico e export cifrato KDBX 4.1 con password/file chiave, gruppi, allegati, storico, cestino e campi personalizzati. Test round-trip con il lettore incluso. Backup SQLite verificati. | Verificare l’output con KeePass reale su più versioni. Aggiungere report di compatibilità e poi XML/HTML/TXT/CSV configurabile. Non confondere backup SQLite con export per KeePass. |
| Import da altri prodotti | KeePass 2.x XML in chiaro in ingresso e uscita, KeePass CSV, CSV generico configurabile, Bitwarden JSON e CSV browser. | Aggiungere un registro di adapter e mappature verificabili. Restano XML KeePass 1.x e altri formati documentati. Ordinare i formati per uso e disponibilità di specifiche/fixture. |
| Stampa | Non presente. | Aggiungere anteprima, scelta dei campi e modalità tabellare/dettagliata. Richiedere avviso per password in chiaro e usare file temporanei sicuri. |
| Configurazione, lingue e accessibilità | Preferenze persistenti, temi, cinque lingue, auto-lock e policy macchina opzionale. | Verificare tastiera completa, screen reader, alto contrasto, DPI e traduzioni. Documentare le differenze tra API native Windows/Linux. |
| Plugin, trigger, scripting | Nessun contratto pubblico per estensioni o automazioni. | Stabilire confini e permessi prima di caricare codice esterno. Tracciare eventi e azioni dichiarativi e negare accesso ai segreti per impostazione predefinita. Compatibilità binaria con plugin KeePass non è un requisito realistico. |

## Principi di implementazione

1. Conservare `SQLitePass.Core` come nucleo di dominio e SQLite come formato nativo. Aggiungere adapter nei confini `SQLitePass.Kdbx` e `SQLitePass.Core.Services` senza sostituire i flussi già verificati.
2. Preservare i vault Format 2. Ogni nuova proprietà deve avere serializzazione retrocompatibile, migrazione testata e strategia di rollback. Le modifiche distruttive al database non sono il percorso predefinito.
3. Rendere esplicita la perdita di dati. Import ed export producono un riepilogo di elementi conservati, convertiti e non supportati. Le operazioni usano staging, cancellazione e sostituzione atomica.
4. Separare interoperabilità KDBX e storage SQLite. SQLitePass non deve imitare il layout fisico KDBX. Deve leggere e generare KDBX ai confini quando serve scambiare dati con KeePass.
5. Mantenere limiti espliciti per dati in chiaro. I test coprono lock, cancellazione, log, clipboard, buffer allegati e fallimenti a metà operazione.
6. Non dichiarare una funzione completa sulla base della UI sola. Servono test del Core, test UI, fixture interoperabili e verifica nativa dove il comportamento dipende dal sistema operativo.

## Scaletta di sviluppo proposta

Le fasi sono incrementali. L’ordine può essere riordinato in base alla priorità prodotto, mantenendo la Fase 0 come prerequisito per cambi di formato e interoperabilità.

### Fase 0 — Inventario e contratti dati

- [x] Fotografare il baseline 1.3.1 e verificare build e test locali.
- [x] Creare un inventario di funzioni KeePass con stato e criterio di completamento.
- [ ] Definire una matrice formale `PwEntry`/`PwGroup`/metadata ↔ KDBX, inclusi campi sconosciuti e perdita controllata.
- [x] Aggiungere fixture cifrate KeePass 2.62 per KDBX 3.1 e 4.0 con campi Unicode e gruppi.
- [ ] Aggiungere fixture più ricche per KDBX 3.x, KDBX 4.0 e 4.1 con storico, allegati, icone, tag, Auto-Type e proprietà gruppo.
- [ ] Aggiungere test di round-trip SQLitePass → KDBX → KeePass e KeePass → KDBX → SQLitePass.

### Fase 1 — Modello di dominio e produttività

- [ ] Completare tag, icone personalizzate, metadati dei gruppi e gestione della cronologia.
- [~] Implementare template di voce e valori predefiniti per database e gruppo. Il gruppo modelli, lo scambio KDBX/XML e la creazione da modello sono disponibili; valori predefiniti per database e gruppo restano aperti.
- [~] Completare ricerca per campo, filtri combinati e selezione multipla. Ricerca e filtri combinati sono disponibili. Le azioni batch funzionano sulle voci visibili con controllo delle revisioni atomico. Modifica batch e selezione tra pagine restano aperte.
- [ ] Migliorare navigazione da tastiera, accessibilità e impostazioni di colonne mantenendo l’esperienza attuale.

### Fase 2 — Interoperabilità bidirezionale

- [x] Implementare export KDBX 4.1 con password e file chiave, staging atomico, preservazione dei dati disponibili e round-trip automatico con il lettore incluso.
- [ ] Aprire KDBX esportati con KeePass reale su più versioni e verificare gruppi, campi protetti, allegati, storico, cestino, tag, date e Auto-Type.
- [x] Aggiungere import KDBX 3.x con limiti AES-KDF e decompressione e fixture indipendente KeePass 2.62.
- [ ] Completare algoritmi e proprietà residue KDBX 3/4, con report per ogni oggetto escluso.
- [~] Importare ed esportare KeePass 2.x XML in chiaro, con fixture KeePass, limiti di parsing e output atomico. Restano KeePass 1.x XML e verifica dell’export con ulteriori versioni KeePass.
- [x] Aggiungere import CSV generico con codifica, sintassi e mappatura configurabili, anteprima mascherata e verifica delle modifiche al file.
- [ ] Aggiungere HTML/TXT e stampa con selezione dei campi, avvisi per l’output in chiaro e test sui file temporanei.
- [ ] Introdurre adapter riusabili e aggiungere i formati esterni documentati in base a priorità e fixture disponibili.

### Fase 3 — Generatore e automazioni di accesso

- [x] Aggiungere profili nominati e set di caratteri personalizzati persistenti nelle preferenze dell'applicazione, senza migrazione del vault.
- [x] Campionare uniformemente tra le stringhe che soddisfano le classi selezionate, anche quando gli insiemi si sovrappongono.
- [x] Implementare pattern KeePass con placeholder, escape, ripetizioni, set personalizzati e permutazione casuale.
- [x] Aggiungere generazione automatica facoltativa per le nuove voci tramite un profilo nominato persistente nelle preferenze locali.
- [x] Aggiungere vincolo di unicità dei caratteri con campionamento uniforme tra risultati validi in modalità a classi.
- [x] Aggiungere profilo derivato dalla password precedente, rispettando pool KeePass e lunghezza della password corrente.
- [x] Aggiungere controlli dedicati per il set speciale KeePass, parentesi, trattino, trattino basso, spazio e Latin-1, mantenendo compatibili i profili precedenti.
- [x] Mostrare fino a 50 candidati entro una finestra di 1,5 secondi dopo almeno due risultati. Annullare la generazione obsoleta e aggiornare le azioni di copia/uso alla selezione. Mostrare la media euristica senza ordinamento per punteggio.
- [x] Implementare e verificare la valutazione qualità KeePass 2.62 in bit, includendo pattern, password popolari e varianti leet, ripetizioni, sequenze numeriche e sequenze a differenza costante per valori fino a 256 unità UTF-16.
- [~] Estendere Auto-Type con associazioni per finestra, token e gestione dei match ambigui. Associazioni e selezione dei match multipli sono disponibili, restano altri token e l’espansione dei filtri.
- [~] Implementare TOTP RFC 6238 e HOTP RFC 4226 con campi KeePass, `{TIMEOTP}`/`{HMACOTP}`, wizard, preview, import URI da testo o immagine, display, copia, contatore atomico e test standard. Resta l’indicazione verificata dello scostamento orologio.
- [ ] Prototipare integrazione browser con verifica dell’origine e permessi minimi, mantenendola separata dall’Auto-Type desktop.

### Fase 4 — Database multipli e sincronizzazione SQLite

- [ ] Supportare più vault aperti con lock e UI per vault indipendenti.
- [ ] Rilevare modifiche esterne e offrire reload, copia di sicurezza o merge senza sovrascrittura silenziosa.
- [ ] Progettare merge per UUID/revisione, storico dei conflitti e cancellazioni, dopo autenticazione completa dei due vault.
- [ ] Usare SQLite online backup, checkpoint e staging per trasferimenti. Copie di file attivi con WAL non devono diventare un percorso supportato.
- [ ] Definire prima protocolli e file system supportati, poi aggiungere eventuali provider remoti come adapter.

### Fase 5 — Estensioni, trigger e CLI

- [ ] Definire API versionata con permessi e isolamento prima di caricare estensioni.
- [ ] Implementare trigger evento-condizione-azione con allowlist di azioni e audit visibile.
- [ ] Pubblicare CLI/API per operazioni senza UI con autenticazione esplicita, stdout sicuro e nessun segreto nei log.
- [ ] Valutare un modello di compatibilità d’uso per estensioni KeePass senza promettere compatibilità binaria dei plugin.

### Fase 6 — Parità di release e verifica

- [ ] Eseguire matrice Windows/Linux su build, test, accessibilità, clipboard, lock di sessione e Auto-Type.
- [ ] Completare prove native di database grandi, crash durante WAL/checkpoint, lock concorrenti e recupero.
- [ ] Verificare KDBX esportati con KeePass reale e importati da più versioni, mantenendo fixture e report di provenienza.
- [ ] Commissionare revisione indipendente di storage, import/export e superfici di estensione.
- [ ] Aggiornare conteggi e cronologia del catalogo solo quando i test associati sono archiviati.

## Gate di completamento

Una voce passa a **Completa** dopo test automatici mirati, test regressivi, aggiornamento della documentazione, verifica della sicurezza pertinente e, per formati o API native, prova d’interoperabilità o su entrambe le piattaforme. Il report del catalogo va aggiornato nello stesso cambiamento. La parità complessiva richiede che tutte le funzioni integrate nel perimetro KeePass 2.x siano complete oppure motivate come fuori ambito.
