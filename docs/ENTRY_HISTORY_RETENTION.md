# Conservazione della cronologia

KeePass mantiene una cronologia per ogni voce e può limitare il numero o la dimensione delle revisioni. SQLitePass applica la stessa policy ai salvataggi delle voci e conserva il modello nativo nel payload cifrato già esistente.

## Limiti per vault

In **Impostazioni predefinite del vault** si configurano due valori indipendenti:

- Numero massimo di revisioni per voce. Il default è 10. Il valore zero rimuove tutte le revisioni quando la voce viene salvata.
- Dimensione massima per voce. Il default è 6 MiB. Nei nuovi vault importati da KDBX il campo indica la stima KeePass. Nei vault nativi e in quelli già esistenti la soglia continua a riferirsi al JSON della revisione.
- **Senza limiti** imposta il valore KeePass `-1`. Il limite rigido di 64 MiB per il payload cifrato di una voce continua ad applicarsi.

Quando viene applicato un limite, SQLitePass rimuove prima le revisioni con `SavedAt` meno recente e mantiene quelle più recenti. La policy viene applicata alla successiva scrittura della voce. Il salvataggio delle impostazioni non carica e riscrive in massa tutte le voci.

## Eliminare una revisione specifica

Nella scheda Cronologia di entrambi gli editor si può selezionare una revisione e rimuoverla senza cancellare le altre. SQLitePass chiede conferma, pulisce in memoria i valori sensibili della revisione rimossa e rileva la modifica della cronologia durante la preparazione del salvataggio. La rimozione viene persistita insieme alla voce dopo il controllo della revisione attesa. Se l’utente annulla la modifica dell’intera voce, anche la cancellazione selettiva viene scartata.

La rimozione dalla voce non è una garanzia di cancellazione fisica o sicura. Copie di backup del vault possono ancora contenere la revisione.

## Manutenzione globale per età

Dal menu **Strumenti → Manutenzione della cronologia** si possono eliminare da tutte le voci le revisioni salvate prima della soglia scelta, da 1 a 365000 giorni. Sono incluse le voci attive, quelle nel cestino e quelle del gruppo modelli. La soglia è calcolata in UTC e la revisione viene rimossa solo quando il suo `SavedAt` precede il momento limite.

SQLitePass crea una copia di recupero prima di iniziare. La scansione è paginata e tutte le modifiche vengono applicate in un’unica transazione SQLite. Ogni voce modificata riceve una nuova revisione e un nuovo timestamp. Se l’operazione viene annullata o un record non supera i controlli, la transazione viene annullata integralmente. Le copie di backup precedenti e la copia di recupero possono ancora contenere le revisioni rimosse.

## Come viene calcolata la dimensione

Per i nuovi vault creati da KDBX, anteprima e scritture usano la stima di [KeePass 2.x, PwEntry.GetSize](https://github.com/dlech/KeePass2.x/blob/master/KeePassLib/PwEntry.cs#L733-L773). Una revisione senza storico annidato parte da 276 byte. Ogni stringa aggiunge 40 byte più due per unità UTF-16 di chiave e valore. Con i cinque campi standard vuoti sono 534 byte. Contano anche i byte originali degli allegati e i loro nomi, tag, associazioni e sequenza Auto-Type, URL alternativo e CustomData. La soglia esatta conserva la revisione. Il superamento di un solo byte può rimuoverla. Il limite per numero viene applicato per primo.

Per una revisione KDBX SQLitePass calcola la misura dai campi presenti e dai dati importati e la conserva nel payload cifrato. Una chiave mancante pesa meno di una stringa vuota. Le nuove revisioni SQLitePass hanno tutti e cinque i campi. Un successivo export ricrea anche le chiavi standard mancanti e può cambiare la stima alla reimportazione. Restano i limiti separati del formato di scambio, inclusi i 50 elementi per voce in import e i limiti sulle dimensioni. La stima non misura lo spazio su disco.

I vault già esistenti, anche quelli importati in passato, e i nuovi vault nativi continuano a contare i byte UTF-8 dell’intera revisione JSON, compresi snapshot e allegati codificati. KDBX e XML trasferiscono i limiti numerici. L’import XML di singole voci mantiene le impostazioni del destinatario. Cambiare il limite preserva il criterio del vault.

## Evidenze del 27 dicembre 2026

KeePass 2.61.1 e SQLitePass concordano su 1.225 byte per la revisione di ciascuna delle [tre fixture indipendenti](../SQLitePass.Tests/Fixtures/KDBX-PRODUCER-FIXTURE.md). I test coprono 723/724 byte, 533/534 dopo una modifica, campi omessi, caratteri fuori dal piano multilingue di base, allegati, conteggio zero e dimensione illimitata. Per i vault nativi resta la regressione di riapertura con il limite JSON.

## Compatibilità dei vault

I limiti per voce risiedono nel metadata JSON autenticato. Per i default i campi restano omessi, così la canonicalizzazione dei metadata dei vault SQLitePass Format 2 già esistenti non cambia. Questi vault usano i default senza migrazione di schema. La migrazione dei vault Format 1 conserva invece il precedente limite di 50 elementi e imposta la dimensione senza limiti, per non eliminare revisioni già memorizzate durante la conversione. La manutenzione globale usa gli stessi payload cifrati esistenti e non aggiunge colonne né richiede migrazioni. Le impostazioni non sono segreti e restano leggibili nel metadata come gli altri parametri non riservati.

Il flag autenticato `UseKeePassHistorySize` viene scritto solo nei nuovi vault da KDBX. Il valore falso resta omesso. Per leggere un vault che usa il nuovo flag serve una versione che riconosca questo metadato. Conservare il KDBX originale finché il nuovo vault è stato verificato. Non rimuovere manualmente il flag.

## Limiti della cancellazione

La rimozione dalla cronologia non azzera i file di backup né garantisce la cancellazione fisica dei dati precedenti dal supporto.
