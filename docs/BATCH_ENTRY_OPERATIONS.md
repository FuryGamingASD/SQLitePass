# Operazioni su più voci

SQLitePass consente di selezionare più voci visibili e applicare insieme le operazioni comuni di organizzazione. Le funzioni sono disponibili nelle interfacce WPF e Avalonia.

## Operazioni disponibili

- Spostare le voci selezionate in un gruppo scelto.
- Spostarle nel cestino con una conferma unica.
- Ripristinarle dal cestino in un gruppo scelto.
- Eliminare definitivamente dal cestino con una conferma unica.

Le operazioni di spostamento, cestinamento e ripristino controllano la revisione attesa di ogni voce e aggiornano tutte le voci nella stessa transazione SQLite. Se una voce è stata modificata, rimossa o spostata da un’altra sessione, la transazione viene annullata per l’intero gruppo selezionato. Dopo aver aggiornato l’elenco, l’utente può ripetere l’azione.

La selezione riguarda le righe caricate nella pagina di risultati corrente. Una ricerca o un filtro può ridurre le righe disponibili, ma la selezione non attraversa pagine diverse. L’API Core limita un singolo batch a 100.000 identificativi validi.

Le interfacce disattivano le azioni che hanno senso per una sola voce durante una selezione multipla, inclusi modifica, copia delle credenziali, apertura dell’URL e Auto-Type. Le voci spostate conservano i campi, gli allegati e la cronologia perché il provider aggiorna e cifra nuovamente il payload completo. Il formato del vault esistente non cambia e non è richiesta una migrazione.

## Limiti attuali

Non è ancora possibile modificare in batch campi o proprietà delle voci. La selezione tra pagine e la modifica simultanea con anteprima delle differenze richiedono un flusso dedicato.

I test Core verificano il rollback in caso di revisione obsoleta e la conservazione di campi protetti e allegati. Un test Avalonia end-to-end percorre selezione, spostamento, cestinamento, ripristino ed eliminazione permanente. Il progetto WPF viene compilato dalla verifica Release.

Lo stato di parità e le prossime priorità sono nel [catalogo KeePass](audit/KEEPASS_FEATURE_CATALOG.md) e nella [roadmap di sviluppo](audit/KEEPASS_PARITY.md).
