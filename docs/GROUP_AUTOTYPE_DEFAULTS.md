# Regole di gruppo e sequenze Auto-Type

SQLitePass conserva nel payload cifrato di ogni gruppo le proprietà comportamentali KeePass `EnableAutoType` e `EnableSearching`, oltre alla sequenza Auto-Type predefinita. Le regole booleane hanno tre stati. **Eredita** non scrive un override, mentre **Attivato** e **Disattivato** impostano un valore esplicito. La risoluzione parte dal gruppo della voce e risale agli antenati. Se nessun gruppo specifica il valore, Auto-Type e ricerca sono attivi.

## Configurazione

Aprire **Modifica gruppo** in WPF o Avalonia per impostare la sequenza Auto-Type e le due regole di comportamento. Per impostare i default dell’intero vault, modificare il gruppo radice nella finestra [Impostazioni predefinite del vault](VAULT_DEFAULTS.md). La sequenza vuota rimuove l’override e riattiva l’ereditarietà. È limitata a 4.096 caratteri.

Una regola Auto-Type disattivata impedisce sia l’inserimento della voce tra i candidati globali sia la sua esecuzione dopo la conferma. La selezione della finestra, le associazioni e la regola del singolo gruppo vengono ricontrollate prima di eseguire l’inserimento.

La regola di ricerca agisce sulle ricerche, inclusi testo, tag, scadenza e ricerca avanzata. La normale visualizzazione della cartella selezionata resta disponibile. Nel dialogo di ricerca avanzata si può scegliere **Ignora le impostazioni di ricerca dei gruppi** per includere anche gruppi disabilitati, come l’opzione corrispondente di KeePass.

Le nuove voci iniziano senza override di sequenza. Per una voce esistente, una sequenza specifica prevale sul default ereditato. Un’associazione Auto-Type che corrisponde alla finestra attiva prevale sulla sequenza predefinita. Modificare le proprietà del gruppo non riscrive le voci.

Il comando **Modifica proprietà dei gruppi** consente di applicare in batch, ai gruppi non di sistema selezionati, anche un nome comune e lo stato espanso/collassato. Il nome viene ripulito dagli spazi esterni e validato dal Core; le proprietà non selezionate restano invariate e il salvataggio mantiene controllo delle revisioni e atomicità.

## Importazione ed esportazione

KDBX e XML mantengono le sequenze di gruppo. Quando una voce eredita una sequenza che contiene caratteri letterali nella sua modalità SQLitePass, l’esportazione scrive un override di voce con le escape KeePass necessarie. Le voci che usano già la stessa sintassi continuano a ereditare. Questo preserva il comportamento delle voci esistenti, comprese le revisioni esportate. In KeePass, le nuove voci erediteranno la sequenza di gruppo secondo la sintassi KeePass.

- KDBX importa le proprietà della radice e di tutti i gruppi attivi, inclusi quelli vuoti, ed esporta i valori presenti nella gerarchia.
- KeePass XML esporta le regole e importa tutti i sottogruppi, inclusi i gruppi vuoti e annidati senza voci. Quando un percorso corrisponde a un gruppo esistente, un valore esplicito sorgente viene applicato solo se il gruppo di destinazione non ha già un override. I default Auto-Type dei gruppi esistenti restano invariati.
- Le regole esplicite del gruppo radice XML non vengono applicate durante l’unione in un vault esistente, perché cambierebbero il comportamento delle voci già presenti. L’interfaccia avvisa prima dell’importazione. L’import KDBX in un nuovo vault conserva invece le regole della radice.

Le proprietà booleane sono opzionali e assenti dai payload SQLite quando impostate su **Eredita**. I vault esistenti si aprono senza migrazione e i dati dei gruppi restano cifrati e autenticati.

## Riferimenti KeePass

Le sequenze predefinite e le associazioni sono descritte nella [guida Auto-Type](https://keepass.info/help/base/autotype.html). Modalità e campi della ricerca sono documentati nella [guida Search](https://keepass.info/help/base/search.html). La struttura scambiata con KDBX è descritta nella [specifica ufficiale del formato](https://keepass.info/help/kb/kdbx.html).
