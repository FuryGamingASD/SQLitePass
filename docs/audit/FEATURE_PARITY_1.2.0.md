# Parità funzionale di SQLitePass dalla 1.0.0 alla 1.2.0

Aggiornamento del 24 dicembre 2026: i metadata globali KeePass `Meta/CustomData` sono ora conservati nel payload Format 2 e nei round-trip KDBX/XML con limiti bounded condivisi. L’import XML li mostra per revisione senza applicarli al vault esistente; test mirati KDBX/XML passano 32/32 e non serve una migrazione SQLite. Restano aperti altri oggetti/proprietà non modellati e la verifica reale multi-versione.

Aggiornamento del 24 dicembre 2026: il `CustomData` dei gruppi KeePass è ora conservato per gruppi radice e attivi nel payload Format 2 e nei round-trip KDBX/XML. L’import verso gruppi creati e la scrittura autenticata condividono limiti bounded e rifiuto fail-closed; la suite Debug resta 614/614 e non serve una migrazione SQLite. Restano aperti altri oggetti CustomData, proprietà non modellate e verifiche reali multi-versione.

Aggiornamento del 24 dicembre 2026: le voci KeePass conservano ora il blocco `CustomData` bounded nel payload Format 2 e nei round-trip KDBX/XML. Il limite e la validazione fail-closed coprono chiavi duplicate/vuote, caratteri di controllo e valori oltre 16 KiB; test mirati KDBX/XML passano 32/32, la suite Debug passa 614/614 e non serve una migrazione SQLite. Restano aperti gli altri oggetti CustomData e la verifica reale multi-versione.

Aggiornamento del 24 dicembre 2026: il boundary KDBX conserva `RecycleBinEnabled` nell’import di un nuovo vault e nell’export, usando un campo opzionale del metadata autenticato Format 2. Un valore esplicitamente falso emette un UUID Cestino vuoto; i vault legacy mantengono il fallback storico. Test KDBX mirati passano 27/27; restano aperte le altre proprietà non modellate e la verifica reale multi-versione.

Aggiornamento del 24 dicembre 2026: il report d’import KDBX non segnala più metadata già modellati come `KdbxUnsupportedDatabaseMetadata` in modo incondizionato; i test verificano che il report conservi solo perdite effettive. Le proprietà KeePass non modellate e i round-trip con prodotti reali restano esplicitamente aperti.

Aggiornamento del 24 dicembre 2026: il contratto di modifica batch delle voci è completo per tutte le proprietà utente supportate in WPF/Avalonia — campi standard, URL alternativo, tag, colori, protezioni, icone, Auto-Type, associazioni per finestra, scadenza e custom field per chiave esatta. Validazione Core, controllo revisioni, snapshot selettivi e preservazione di allegati/cronologia sono coperti dai test esistenti; allegati e cronologia restano intenzionalmente fuori dall’editing batch.

Aggiornamento del 24 dicembre 2026: il menu contestuale della voce nei client WPF e Avalonia consente ora di copiare titolo, nome utente, password, URL e note con la stessa pulizia temporizzata e lo stesso lease fail-closed della clipboard protetta. OTP, generatore e Auto-Type restano flussi separati; la verifica UI usa valori sintetici e non dimostra l’interazione con una finestra desktop reale.

Aggiornamento del 23 dicembre 2026: il payload SQLitePass e il boundary KDBX conservano `ForegroundColor` e `BackgroundColor` delle voci, con accettazione limitata a valori vuoti o `#RRGGBB`; test di import/export coprono il round-trip e non viene introdotta una migrazione.

Aggiornamento del 23 dicembre 2026: Auto-Type amplia i placeholder locali con `{ENV_APPDATA}`, `{ENV_LOCALAPPDATA}`, `{ENV_PROGRAMFILES}`, `{ENV_USERPROFILE}` e `{ENV_WINDIR}`. I valori sono letti dal solo contesto locale bounded, diventano testo vuoto quando assenti e non leggono il vault né avviano processi; la suite di riferimento passa 576/576 test.

La **1.2.0 pubblicata ha perso diverse funzioni desktop della 1.1.3**. Il motore del vault e i principali flussi di gestione dei dati sono rimasti disponibili. I pacchetti 1.2.0 usano la nuova interfaccia Avalonia.

Il confronto usa le note di rilascio, il changelog e il codice dei tag. La colonna sul ramo di ripristino descrive il lavoro successivo alla 1.2.0 pubblicata. I risultati in CI e quelli interattivi sono indicati con il loro perimetro. [Note di rilascio](../../RELEASE_NOTES.md) · [Changelog](../../CHANGELOG.md) · [Esito 1.2.0](../releases/RELEASE_OUTCOME_1.2.0.md)

Aggiornamento del 23 dicembre 2026: la [matrice dei contratti dati](KEEPASS_DATA_CONTRACT_MATRIX.md) esplicita la corrispondenza `PwEntry`/`PwGroup`/metadata ↔ KDBX, incluse perdite controllate e prove automatiche; la fixture sintetica KDBX 3.1 copre metadata, icona custom, proprietà gruppo, tag, Auto-Type, allegato e storico. WPF e Avalonia rilevano modifiche esterne al vault osservando database/WAL/SHM e verificando uno snapshot autenticato dopo debounce; il client propone un reload esplicito senza sovrascrittura o merge silenziosi. Il catalogo delle icone personalizzate è cifrato nel metadata Format 2, viene preservato nell’import/export KDBX e XML 2.x, è assegnabile negli editor WPF/Avalonia, mostrato con preview bounded e gestito con inventario/manutenzione reference-safe autenticata. L’editing delle associazioni Auto-Type per finestra valida ora filtri e sequenze della bozza in entrambe le UI senza sostituire dati già salvati in caso di errore; i placeholder deterministici `{C:Commento}`, `{APPDIR}`, `{ENV_DIRSEP}`, `{ENV_PROGRAMFILES_X86}`, `{DB_*}` e `{NEWPASSWORD}` vengono gestiti con contesto bounded, profili locali e senza accesso a processi o contenuti aggiuntivi del vault. `{PASSWORD_ENC}` usa callback UI Windows differiti per DPAPI `CurrentUser`/Base64 con entropia KeePass, `{CLIPBOARD}` e `{CLIPBOARD-SET:/Testo/}` usano callback UI differiti e pulizia temporizzata, mentre `{CMD}` usa solo `M=C` diretto con allowlist, conferma, timeout e output bounded senza shell; `{PICKCHARS}` e `{PICKFIELD}` aggiungono contratti Core per picker differiti e selezione di campi standard/custom. I valori clipboard, il plaintext cifrato e i buffer comando non vengono persistiti; `CLIPBOARD-SET` non invia il proprio valore al target. La manutenzione desktop richiede conferma e crea una copia di recupero prima della scrittura. La suite di riferimento passa 575/575 test; la verifica con KeePass reale resta un gate esterno.

| Versione | Commit | Funzioni introdotte o consolidate |
| --- | --- | --- |
| 1.0.0 | `1ba39ed` | Vault cifrato SQLite, backup, storico, allegati, campi personalizzati, clipboard, generatore, Auto-Type globale, cinque lingue, installer e portatile. |
| 1.0.1 | `acb6599` | Card di sblocco, palette chiare e scure, toolbar, sidebar, ricerca immediata, anteprima, comandi contestuali e blocco in background. |
| 1.0.2 | `d4695b3` | Cestino, import Bitwarden/browser, verifiche di integrità, protezione cattura Windows, log, ordinamento per colonna e drag-and-drop. |
| 1.1.0 | `8e3b683` | Vault Format 2, migrazione e recupero autenticati, revisioni, filtri e paginazione, editor a bozze, reveal temporizzati, espansione dei gruppi, accessibilità e verifiche di release. |
| 1.1.1 | `cbe664d` | Attivazione della copia già in esecuzione su Windows, aggiornamento e disinstallazione con chiusura dell'app. |
| 1.1.2 | `f8c3783` | Aggiornamento dipendenze, conflitti tipizzati, retry delle preferenze e controlli Auto-Type prima e dopo l'input. |
| 1.1.3 | `72c43c5` | Cancellazione Auto-Type alla minimizzazione, blocco per errori inattesi, chiusura sicura dell'editor, pulizia dei journal e startup Windows. |
| 1.2.0 | `87b6e8e` | Applicazione Avalonia condivisa, pacchetti Windows/Linux e due feed. Baseline effettivamente distribuita oggetto dell'audit. |

## Vault, dati e distribuzione

| Area | 1.2.0 pubblicata | Evidenza o differenza |
| --- | --- | --- |
| Crittografia e autenticazione | Presente | AES-256-GCM, Argon2id, password, file chiave e file chiave senza password. Il Core condiviso conserva Format 2, revisioni, epoche della chiave, contesto autenticato e manifest. |
| Compatibilità 1.0.x e cambio credenziale | Presente | Migrazione legacy con conferma e snapshot, verifica credenziali, cambio password e rotazione del file chiave nel Core. La pipeline verifica anche l'aggiornamento del pacchetto da 1.1.3. |
| Backup, journal e ripristino | Presente con flusso diverso | Backup verificati, più generazioni e destinazione secondaria. Il ripristino Avalonia scrive a un percorso nuovo. I flussi WPF di sostituzione e conservazione dei journal restano verificati nel Core e descritti come comportamento storico. |
| Voci, gruppi, cestino | Presente | Creazione, modifica, duplicazione, spostamento, cancellazione, vuotamento e ripristino verso un gruppo scelto. Test desktop e test del Core verificano revisioni, operazioni concorrenti e contenuti dei sottogruppi. |
| Campi personalizzati, allegati, storico e scadenza | Presente | Schede di modifica e operazioni sugli allegati, campi protetti, ripristino e cancellazione dello storico, scadenze. I test controllano recupero di revisioni con allegati e campi. La visualizzazione della dimensione era assente nella lista e torna nel ramo di ripristino. |
| Importazione ed esportazione | Presente | Import KeePass CSV, Bitwarden JSON e CSV browser. Conferma, progresso e annullamento. Esportazione CSV delle voci attive con conferma per l'output in chiaro. La suite verifica atomicità e preservazione della destinazione su errori. |
| Ricerca, filtri e memoria | Presente con interfaccia ridotta | Ricerca globale, ambito cestino, tag esatto, scadenza, ordinamento dal selettore e cursori. Rimangono il limite di pagina, la validazione dei record e il caricamento separato dei dati pesanti. |
| Clipboard e segreti | Presente con differenze per piattaforma | Scadenza, ownership, pulizia al lock e protezioni richieste al sistema. I probe verificano un secondo processo, scadenza e preservazione del contenuto sostituito. Cronologia e cloud Windows dipendono dalla configurazione. |
| Generatore e localizzazione | Presente | Generatore con classi di caratteri e indicatore di qualità. Le cinque lingue sono incluse e i test verificano la parità delle chiavi. |
| Sessione ed errori | Presente con una perdita desktop | Lock, inattività, minimizzazione configurabile, Win+L, logind/sospensione e Xfce. Il tag 1.2.0 testa il blocco dopo un errore del dispatcher. Mancava la conferma per la bozza dell'editor. Il ramo ne verifica la chiusura durante un blocco. |
| Cattura dello schermo | Presente su Windows | La verifica nativa controlla l'affinità della finestra. Il test non equivale a un collaudo di tutti i percorsi di cattura. La protezione Windows non ha un equivalente implementato per Linux. |
| Preferenze, confezionamento e ciclo di vita | Presente con differenze per piattaforma | Preferenze con conflitti e retry, verifica aggiornamento/installer/disinstallazione Windows, AppImage e aggiornamento in-place Linux, feed separati. Istanza singola e registrazione all'avvio sono funzioni Windows. |

[Verifica del tag 1.2.0](https://github.com/FuryGamingASD/SQLitePass/actions/runs/45067716207) · [Provenienza dei pacchetti pubblici](https://github.com/FuryGamingASD/SQLitePass/releases/download/v1.2.0/release-provenance.json)

## Regressioni dell'interfaccia e stato del ripristino

| Funzione della 1.1.3 | Cosa fa la 1.2.0 pubblicata | Ramo di ripristino Avalonia |
| --- | --- | --- |
| Sblocco a card, logo e palette curate | Mostra un form Fluent generico. | Card centrata, asset del progetto, campi allineati, palette Zinc e Slate riprese dalla 1.1.3. |
| Elenco dei vault recenti e indicazione del backup | Mostra un percorso testuale. Non aggiorna la lista dei recenti. | Selettore dei recenti aggiornato dopo lo sblocco e indicazione di presenza del backup. Il recupero ne valida autenticità e integrità. |
| File chiave opzionale e reveal della password di sblocco | I campi sono sempre presenti. Manca il reveal. | Checkbox, campo a richiesta e reveal di 15 secondi, annullato su deattivazione, autenticazione e blocco. |
| Impostazioni e cambio tema | Impostazioni nel menu File e nella schermata di sblocco. Tema selezionabile dalle impostazioni. Manca l'azione diretta. | Impostazioni visibili in entrambe le schermate e cambio chiaro/scuro immediato con salvataggio della preferenza. |
| Menu, barra con icone e comandi contestuali | Menu ridotti, azioni principali distribuite in più righe. | Barra con le icone originali e menu per voci e gruppi. Tornano la creazione di una voce dal menu del gruppo, il comando contestuale per svuotare il cestino e il pulsante Nuova voce quando la lista è vuota. |
| Sidebar dei gruppi, espansione, percorso | Combobox con percorsi, senza albero. | Albero espandibile con icone, cestino, percorso e preferenze per vault. |
| Drag-and-drop e riordino | Spostamento tramite dialoghi e riordino da menu. Manca il trascinamento. | Trascinamento di voci e gruppi, ordinamento relativo e spostamento alla radice. Le prove X11 confermano lo spostamento di una voce, l'annidamento e il riordino di cartelle. Il runner Windows ha verificato il trascinamento da una cartella non selezionata e la persistenza dopo la riapertura del vault. |
| Intestazioni cliccabili, lista più ricca | Elenco a tre colonne, sorting da selettore. | Titolo, utente, password, URL, note e ultima modifica con intestazioni ordinabili. Note e data si nascondono quando lo spazio è ridotto. |
| Ricerca mentre si digita | Invio o comando di ricerca. | Ricerca ritardata durante la digitazione, con i filtri e le pagine esistenti. |
| Doppio clic e anteprima | Mancano le azioni sul doppio clic, la colonna password e il pannello dedicato. | Doppio clic apre la scheda su titolo, copia su utente/password e apre l'URL. Tornano anteprima, copia rapida, qualità e reveal temporizzati. |
| Modifiche non salvate | Salvataggio su bozza, validazione e confronto finale. Chiusura senza indicatore o conferma. | Indicatore e conferma sul comando di chiusura. Il lock può chiudere la scheda con la conferma già aperta. |
| Scorciatoie desktop | Auto-Type dalla voce selezionata. Mancano vari comandi a tastiera. | Comandi locali tra cui Ctrl+H, F5, Ctrl+I, Ctrl+G e Ctrl+L. Su Windows torna Ctrl+Alt+A. La prova nativa esercita conferma della destinazione e invio della sequenza sintetica al processo verificato. |
| Accessibilità, geometria e rifiniture WPF | Etichette Avalonia e controllo da tastiera di base. La matrice di layout e contrasto WPF non misura la UI Avalonia. | Etichette e tooltips, layout compatto e chiaro/scuro, palette ad alto contrasto su richiesta del sistema e dimensioni delle finestre salvate. Restano le prove native della matrice DPI, Narrator e contrasto. |

## Verifiche del ramo di ripristino

- Il test desktop con vault sintetico esercita la navigazione dell'albero con il mouse, i doppi clic su titolo, utente e password, il tema e la chiusura dell'editor mentre è aperta la conferma di scarto.
- Su Linux, in una sessione X11 isolata, i doppi clic hanno copiato i valori sintetici e aperto l'editor nativo. La riapertura del vault ha confermato lo spostamento di una voce, l'annidamento, il riordino e lo spostamento di una cartella alla radice. Il collaudo ha anche verificato il salvataggio del tema, l'apertura delle impostazioni, il menu contestuale del gruppo e la creazione di una bozza dalla lista vuota.
- La pipeline del ramo esegue la suite condivisa e le verifiche native di avvio, sessione, clipboard, tray e Auto-Type, quindi assembla i pacchetti di prova per Windows e Linux. [Esecuzioni del ramo](https://github.com/FuryGamingASD/SQLitePass/actions/workflows/verify.yml?query=branch%3Acodex%2Favalonia-desktop-parity)
- Il collaudo di distribuzione sul commit `f0c9f0c` ha verificato installazione, aggiornamento dalla 1.1.3 e disinstallazione su Windows. Su Linux ha verificato la sostituzione dell'AppImage, il riavvio e la conservazione del vault partendo da un'AppImage sintetica. [Collaudo di distribuzione](https://github.com/FuryGamingASD/SQLitePass/actions/runs/45095260509)
- Il collaudo della 1.2.1 ha aggiunto trascinamento e Auto-Type globale su Windows e ha verificato l'aggiornamento dai pacchetti pubblici 1.2.0 su entrambi i sistemi. [Collaudo 1.2.1](https://github.com/FuryGamingASD/SQLitePass/actions/runs/45123919637) · [Esito della 1.2.1](../releases/RELEASE_OUTCOME_1.2.1.md)
