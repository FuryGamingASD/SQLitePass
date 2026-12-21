# Conservazione della cronologia

KeePass mantiene una cronologia per ogni voce e può limitare il numero o la dimensione delle revisioni. SQLitePass applica la stessa policy ai salvataggi delle voci e conserva il modello nativo nel payload cifrato già esistente.

## Limiti per vault

In **Impostazioni predefinite del vault** si configurano due valori indipendenti:

- Numero massimo di revisioni per voce. Il default è 10. Il valore zero rimuove tutte le revisioni quando la voce viene salvata.
- Dimensione massima per voce. Il default è 6 MiB. SQLitePass conta i byte UTF-8 della serializzazione JSON di ogni oggetto storico. Questo conteggio comprende il JSON completo dello snapshot, i campi descrittivi e i dati binari inclusi nello snapshot.
- **Senza limiti** imposta il valore KeePass `-1`. Il limite rigido di 64 MiB per il payload cifrato di una voce continua ad applicarsi.

Quando viene applicato un limite, SQLitePass rimuove prima le revisioni con `SavedAt` meno recente e mantiene quelle più recenti. La policy viene applicata alla successiva scrittura della voce. Il salvataggio delle impostazioni non carica e riscrive in massa tutte le voci.

## Eliminare una revisione specifica

Nella scheda Cronologia di entrambi gli editor si può selezionare una revisione e rimuoverla senza cancellare le altre. SQLitePass chiede conferma, pulisce in memoria i valori sensibili della revisione rimossa e rileva la modifica della cronologia durante la preparazione del salvataggio. La rimozione viene persistita insieme alla voce dopo il controllo della revisione attesa. Se l’utente annulla la modifica dell’intera voce, anche la cancellazione selettiva viene scartata.

La rimozione dalla voce non è una garanzia di cancellazione fisica o sicura. Copie di backup del vault possono ancora contenere la revisione.

La misura dei byte segue il payload SQLitePass, quindi può differire dalla stima in memoria di KeePass. Il significato dei limiti e il criterio di rimozione sono equivalenti. I valori della policy in byte e per conteggio vengono trasferiti attraverso KDBX e XML KeePass. L’import KDBX applica i limiti sorgente mentre salva le voci nel nuovo vault. L’import XML di singole voci mantiene le impostazioni del vault di destinazione.

## Compatibilità dei vault

I limiti risiedono nel metadata JSON autenticato. Per i default i campi restano omessi, così la canonicalizzazione dei metadata dei vault SQLitePass Format 2 già esistenti non cambia. Questi vault usano i default senza migrazione di schema. La migrazione dei vault Format 1 conserva invece il precedente limite di 50 elementi e imposta la dimensione senza limiti, per non eliminare revisioni già memorizzate durante la conversione. Le impostazioni non sono segreti e restano leggibili nel metadata come gli altri parametri non riservati.

## Limiti ancora aperti

La scheda Cronologia permette di ripristinare, cancellare tutta la cronologia della voce o eliminare singole revisioni. Resta da aggiungere la manutenzione globale che rimuove revisioni più vecchie di un numero di giorni, disponibile in KeePass.
