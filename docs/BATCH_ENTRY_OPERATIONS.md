# Operazioni su più voci

SQLitePass consente di selezionare più voci visibili e applicare insieme le operazioni comuni di organizzazione. Le funzioni sono disponibili nelle interfacce WPF e Avalonia.

## Operazioni disponibili

- Spostare le voci selezionate in un gruppo scelto.
- Spostarle nel cestino con una conferma unica.
- Ripristinarle dal cestino in un gruppo scelto.
- Eliminare definitivamente dal cestino con una conferma unica.

## Modificare più voci

Con almeno due voci attive selezionate nella pagina corrente, il comando **Modifica voci selezionate** apre l’editor batch. Ogni proprietà modificabile ha un controllo esplicito **Applica**. Solo i campi selezionati vengono copiati nelle voci. Lasciare un campo non selezionato conserva il valore di ogni singola voce, anche quando i valori differiscono. Se si seleziona un campo e lo si lascia vuoto, il valore viene cancellato intenzionalmente.

KeePass descrive lo stesso principio per i campi testuali nella [guida della finestra voce](https://keepass.info/help/v2/entry.html): i valori lasciati invariati mantengono le differenze tra le voci selezionate.

Sono modificabili titolo, nome utente, password, URL, note, tag, stato Auto-Type e sequenza Auto-Type. Le voci che non cambiano non vengono riscritte. Ogni voce modificata riceve uno snapshot della cronologia e il salvataggio passa dall’operazione SQLite batch esistente, con verifica delle revisioni e commit atomico. Un conflitto annulla tutte le modifiche batch e richiede di aggiornare l’elenco.

Campi personalizzati, scadenza, icona, gruppo, associazioni Auto-Type, allegati e cronologia non sono modificabili da questo editor e restano intatti. La selezione riguarda la pagina di risultati corrente e non attraversa pagine diverse. Il formato del vault esistente non cambia e non è richiesta una migrazione.

Le operazioni di spostamento, cestinamento e ripristino controllano la revisione attesa di ogni voce e aggiornano tutte le voci nella stessa transazione SQLite. Se una voce è stata modificata, rimossa o spostata da un’altra sessione, la transazione viene annullata per l’intero gruppo selezionato. Dopo aver aggiornato l’elenco, l’utente può ripetere l’azione.

La selezione riguarda le righe caricate nella pagina di risultati corrente. Una ricerca o un filtro può ridurre le righe disponibili, ma la selezione non attraversa pagine diverse. L’API Core limita un singolo batch a 100.000 identificativi validi.

Le interfacce disattivano le azioni che hanno senso per una sola voce durante una selezione multipla, inclusi copia delle credenziali, apertura dell’URL e Auto-Type. L’editor batch espone soltanto le proprietà elencate sopra. Le altre proprietà, gli allegati e la cronologia sono conservati perché il provider aggiorna e cifra nuovamente il payload completo. Il formato del vault esistente non cambia e non è richiesta una migrazione.

## Limiti attuali

La modifica batch non include ancora proprietà e oggetti non elencati sopra, e la selezione tra pagine resta da implementare. L’editor usa un’applicazione esplicita per campo invece di precaricare un valore comune o presentare un indicatore dedicato per valori misti.

I test Core verificano l’applicazione dei campi, gli snapshot, la conservazione di campi protetti e allegati, il rollback in caso di revisione obsoleta e la persistenza dopo la riapertura dello storage. I test Avalonia percorrono sia le operazioni organizzative batch sia il nuovo editor, compresi l’applicazione della password vuota e il blocco della copia della password negli appunti. Il progetto WPF viene compilato dalla verifica Release.

Lo stato di parità e le prossime priorità sono nel [catalogo KeePass](audit/KEEPASS_FEATURE_CATALOG.md) e nella [roadmap di sviluppo](audit/KEEPASS_PARITY.md).
