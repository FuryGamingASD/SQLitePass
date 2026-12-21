# Sequenze Auto-Type predefinite dei gruppi

SQLitePass supporta una sequenza Auto-Type predefinita per gruppo, come KeePass 2.x. Un gruppo senza sequenza eredita il primo valore configurato risalendo verso la radice. Se nessun gruppo della gerarchia ha un valore, Auto-Type usa `{USERNAME}{TAB}{PASSWORD}{ENTER}`.

## Configurazione

Aprire la finestra di modifica del gruppo e compilare **Sequenza Auto-Type predefinita**. Lasciare il campo vuoto rimuove l’override e riattiva l’ereditarietà. Il valore può contenere fino a 4.096 caratteri. Gli editor dei gruppi sono disponibili nelle interfacce WPF e Avalonia.

Le nuove voci iniziano con la sequenza vuota e usano quindi il valore del gruppo. Per una voce esistente, svuotare la sua sequenza predefinita per attivare l’ereditarietà. Una sequenza specifica della voce prevale sul gruppo. Se una regola Auto-Type associata alla finestra corrisponde, viene usata la sequenza dell’associazione.

Le modifiche ai gruppi non riscrivono le voci. Di conseguenza una modifica al valore ereditato si applica subito alle voci che non hanno una sequenza specifica. Le voci con sequenza esplicita non cambiano.

## Importazione ed esportazione

- KDBX conserva il valore della radice e i valori dei gruppi che hanno voci attive. I gruppi vuoti continuano a essere segnalati come non importati. L’esportazione KDBX scrive i valori presenti nella gerarchia.
- KeePass XML conserva le sequenze dei gruppi esportati. In importazione, le sequenze dei gruppi vengono applicate ai gruppi materializzati dai percorsi delle voci. Se la sequenza XML della radice è l’unico valore predefinito applicabile, viene mantenuta sulle voci importate senza override.
- Quando un percorso importato coincide con un gruppo già presente, SQLitePass mantiene le impostazioni del gruppo esistente. Per evitare modifiche indirette alle voci già salvate, un import non sostituisce un override preesistente del gruppo.

I campi aggiunti ai payload dei gruppi sono opzionali e omessi quando vuoti. I vault esistenti si aprono senza migrazione e i dati dei gruppi restano cifrati con autenticazione nel formato SQLitePass attuale.

La modifica del valore predefinito della radice non è esposta nell’editor dei gruppi. Può essere conservata tramite importazione KDBX e riutilizzata nell’esportazione.

## Riferimento KeePass

KeePass documenta la sequenza predefinita Auto-Type e l’ereditarietà dai gruppi nella [guida Auto-Type](https://keepass.info/help/base/autotype.html).
