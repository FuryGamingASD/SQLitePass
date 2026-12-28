# Operazioni su più voci

La selezione viene invalidata quando cambia la query o lo snapshot. Il lock la elimina. Dopo un aggiornamento HOTP locale viene riselezionata solo la revisione appena salvata e riletta.

**Keyboard selection.** With focus in the entry list, Ctrl+A selects the displayed entries. In Avalonia, selections from other pages of the same query remain selected. Use the clear-selection action to remove the full selection. Existing batch limits and revision checks still apply.

SQLitePass consente di selezionare più voci visibili e applicare insieme le operazioni comuni di organizzazione. Le funzioni sono disponibili nelle interfacce WPF e Avalonia.

## Operazioni disponibili

- Spostare le voci selezionate in un gruppo scelto.
- Spostarle nel cestino con una conferma unica.
- Ripristinarle dal cestino in un gruppo scelto.
- Eliminare definitivamente dal cestino con una conferma unica.

## Modificare più voci

Con almeno due voci attive selezionate, il comando **Modifica voci selezionate** apre l’editor batch. Avalonia mantiene la selezione passando tra pagine della stessa ricerca o filtro. WPF mostra l’elenco non paginato. La selezione viene azzerata quando cambia la query.

Ogni proprietà modificabile ha un controllo esplicito **Applica**. Solo i campi selezionati vengono copiati nelle voci. Lasciare un campo non selezionato conserva il valore di ogni singola voce, anche quando i valori differiscono. Se si seleziona un campo e lo si lascia vuoto, il valore viene cancellato intenzionalmente.

KeePass descrive lo stesso principio per i campi testuali nella [guida della finestra voce](https://keepass.info/help/v2/entry.html): i valori lasciati invariati mantengono le differenze tra le voci selezionate.

I colori di primo piano e sfondo sono modificabili con controlli separati. Sono accettati valori vuoti oppure `#RRGGBB`; un campo selezionato e vuoto cancella il colore. La validazione avviene prima della mutazione batch.

La protezione KeePass dei cinque campi standard è modificabile con un controllo separato e cinque flag (`Title`, `UserName`, `Password`, `URL`, `Notes`). Il valore viene applicato come marker per-entry usato negli export KDBX/XML; SQLitePass continua a proteggere il vault con la propria cifratura indipendentemente da questi marker. Bitmask sconosciute vengono rifiutate prima della mutazione.

Sono modificabili titolo, nome utente, password, URL, URL alternativo, note, tag, icona standard, icona personalizzata, stato Auto-Type, sequenza Auto-Type, associazioni Auto-Type per finestra, offuscamento a due canali, modificatori KeePass, alias `~` come Invio e scadenza. L’indice dell’icona standard accetta i valori KeePass 0–68. L’icona personalizzata è scelta dal catalogo già autenticato e l’opzione **Nessuna icona** cancella il riferimento. L’editor delle associazioni sostituisce l’elenco completo con una copia validata per tutte le voci selezionate; filtri e sequenze vengono controllati prima della mutazione. L’URL alternativo usa lo stesso limite di lunghezza del normale editor. La scadenza può essere impostata alla stessa data per tutte le voci selezionate oppure rimossa. L’editor richiede una data quando si attiva la scadenza. Un’azione separata permette di aggiungere o sostituire un campo personalizzato con chiave esatta, oppure di rimuoverlo dalle voci selezionate. La sostituzione conserva la protezione esistente per ogni voce per default; un controllo opzionale applica esplicitamente lo stesso marker anche ai campi già esistenti. I campi nuovi sono protetti per impostazione iniziale. Un campo non presente in una voce viene creato durante l’operazione di aggiunta o sostituzione. Le voci che non cambiano non vengono riscritte. Ogni voce modificata riceve uno snapshot della cronologia e il salvataggio passa dall’operazione SQLite batch esistente, con verifica delle revisioni e commit atomico. Un conflitto annulla tutte le modifiche batch e richiede di aggiornare l’elenco.

Gruppo, allegati e cronologia non sono modificabili da questo editor e restano intatti. Il formato del vault esistente non cambia e non è richiesta una migrazione.

Le operazioni di spostamento, cestinamento e ripristino controllano la revisione attesa di ogni voce e aggiornano tutte le voci nella stessa transazione SQLite. Se una voce è stata modificata, rimossa o spostata da un’altra sessione, la transazione viene annullata per l’intero gruppo selezionato. Dopo aver aggiornato l’elenco, l’utente può ripetere l’azione.

In Avalonia il conteggio della selezione resta visibile durante la navigazione tra pagine e il comando **Annulla selezione** la azzera. Una query diversa o il blocco del vault cancellano la selezione. Se il contenuto autenticato del vault cambia, le selezioni fuori dalla pagina visibile vengono eliminate; quelle ancora visibili si riallineano alle revisioni appena caricate. Le modifiche batch verificano comunque tutte le revisioni attese e annullano l’intera transazione se interviene un conflitto. I batch sono limitati a 100.000 identificativi validi. Oltre il limite, le azioni batch si disattivano e il conteggio indica il limite applicabile.

Le interfacce disattivano le azioni che hanno senso per una sola voce durante una selezione multipla, inclusi copia delle credenziali, apertura dell’URL e Auto-Type. L’editor modifica un solo campo personalizzato per operazione e identifica il campo tramite corrispondenza esatta della chiave. Se una voce selezionata contiene chiavi duplicate uguali alla chiave scelta, l’operazione viene rifiutata prima di modificare qualunque voce. Questo conclude il perimetro delle proprietà utente modificabili in batch: gli allegati e la cronologia sono conservati perché il provider aggiorna e cifra nuovamente il payload completo e restano intenzionalmente fuori dall’editor batch. Il formato del vault esistente non cambia e non è richiesta una migrazione.

## Limiti attuali

La modifica batch dei gruppi è disponibile dal comando **Modifica proprietà dei gruppi**: per i gruppi non di sistema consente nome, tag, icona standard/personalizzata, regole Auto-Type/ricerca, note, stato espanso e scadenza. La scadenza può essere impostata alla stessa data per tutti i gruppi selezionati oppure rimossa; un campo non selezionato resta invariato. WPF e Avalonia usano controlli espliciti **Applica** invece di precaricare un valore comune o presentare un indicatore dedicato per valori misti.

I test Core verificano l’impostazione e la rimozione della scadenza, l’assenza di snapshot per valori già uguali, aggiunta, sostituzione e rimozione dei campi personalizzati, protezioni individuali, snapshot, conservazione degli allegati, chiavi duplicate, rollback in caso di revisione obsoleta e persistenza dopo la chiusura e la riapertura del vault. Il test Avalonia copre la modifica della scadenza e dei campi personalizzati nel dialogo condiviso, mentre il round-trip storage verifica i valori salvati. Sono coperti anche selezione e modifica tra pagine, operazioni organizzative batch, password vuota e blocco della copia negli appunti. Il progetto WPF viene compilato dalla verifica Release.

Lo stato di parità e le prossime priorità sono nel [catalogo KeePass](audit/KEEPASS_FEATURE_CATALOG.md) e nella [roadmap di sviluppo](audit/KEEPASS_PARITY.md).
