# Unire copie di un vault

La funzione di merge lavora su tre copie SQLitePass Format 2 già aperte e sbloccate in finestre distinte. Le copie devono avere lo stesso `VaultId` e le stesse identità dei gruppi di sistema. Le finestre devono riferirsi a file distinti. L’interfaccia usa la finestra corrente come destinazione e chiede di scegliere una base comune e una sorgente.

L’applicazione autentica e confronta le tre copie prima di scrivere. Non può dimostrare la storia di derivazione dei file. Chi avvia il merge deve scegliere una copia realmente comune e anteriore alle due diramazioni. Il confronto non modifica alcun file.

## Identità e confronto

- L’`Id` SQLitePass identifica il record nativo. Il merge usa questo ID per confrontare gruppi e voci.
- `KeePassUuid` resta un identificatore del formato di interscambio. Un UUID duplicato fra record nativi differenti genera un conflitto ambiguo e non crea collegamenti automatici.
- La revisione è locale alla singola copia. Le revisioni e i timestamp non scelgono il vincitore e non sostituiscono il confronto dei contenuti.
- `KeePassDeletedObjects` è una raccolta distinta di tombstone di interscambio. Un tombstone non elimina una voce SQLitePass con un `Id` coincidente.
- L’assenza di un record, di un’icona o di un tombstone non è una cancellazione. Una voce rimossa dal Cestino tramite eliminazione definitiva non viene ricreata da una copia divergente.

Le modifiche non conflittuali della sorgente vengono applicate. Una modifica concorrente allo stesso record richiede di mantenere la destinazione, usare il record sorgente oppure usare la base comune. La scelta sostituisce il record completo, comprese cronologia e allegati. Per le icone personalizzate la collisione riguarda l’UUID dell’icona. Gruppi ciclici o gerarchie non valide non vengono applicati.

Una voce o un gruppo nel Cestino è riconosciuto tramite l’ascendenza autenticata dei gruppi. Lo spostamento di un gruppo con discendenti preserva la struttura. Un edit nei discendenti contrapposto allo spostamento del gruppo nel o fuori dal Cestino richiede una decisione esplicita. Le voci eliminate e i discendenti restano esclusi da ricerca ordinaria, riferimenti, Auto-Type e OTP.

La verifica di conflitto è simmetrica fra sorgente e destinazione. Copre spostamento nel Cestino e ripristino, anche quando il record modificato è dentro gruppi annidati. La scelta applica il gruppo e i discendenti coinvolti dal lato selezionato. `KeepDestination` conserva la gerarchia e i dati della destinazione senza applicare le modifiche della sorgente coinvolte nel conflitto.

## Revisione e applicazione

La revisione mostra conteggi, tipo di record e identificatori abbreviati. Non mostra titoli, nomi utente, password, URL, note, campi personalizzati, allegati o contenuto della cronologia. Prima dell’applicazione una finestra di conferma spiega l’ambito della scrittura e la sostituzione completa dei record scelti.

Dopo la conferma, il Core riautentica gli snapshot di base e sorgente. Controlla lo snapshot di destinazione dentro la transazione di scrittura. Se una copia cambia, il piano è obsoleto e va confrontato di nuovo. La destinazione riceve una copia `pre-merge` con integrità SQLite e autenticazione verificate. Tutte le modifiche, la verifica della struttura finale e la traccia delle decisioni vengono quindi scritte nella sola destinazione in una transazione autenticata.

Non esiste un commit atomico distribuito sui tre file. Base e sorgente non vengono scritte. Una modifica successiva alla sorgente può richiedere un altro confronto. Un conflitto tardivo, un annullamento o un errore prima del commit lascia la transazione di destinazione non applicata.

La traccia protetta contiene identificatori, tipi di conflitto, scelte, conteggio delle modifiche automatiche e gli identificatori di snapshot. È cifrata nel campo `CustomData` già esistente del gruppo radice e non contiene valori dei record. È limitata a 64 record recenti. Durante la rotazione della master key, le tracce che si autenticano con la chiave corrente vengono decifrate e cifrate con la chiave sostitutiva nella stessa transazione del rekey. Restano leggibili dopo la chiusura e la riapertura del vault. Dati di audit già non autenticabili restano opachi e non vengono ricostruiti. Il campo usa la struttura autenticata già presente nel Format 2, quindi non sono introdotti schema, manifest o migrazioni nuovi. Nello scambio KDBX/XML la coppia `CustomData` può essere trasportata insieme agli altri dati del gruppo.

La chiave d’idempotenza include gli snapshot di base, sorgente e destinazione con le scelte. Il record di audit conserva anche un fingerprint del contenuto autenticato risultante, normalizzato per la traccia di merge e i metadati temporali di transazione. L’hash viene calcolato a parti e i buffer temporanei vengono cancellati. Così una seconda applicazione della stessa decisione `KeepDestination` riconosce il risultato dopo chiusura e riapertura senza cambiare lo snapshot o duplicare l’audit. Una modifica reale a un record cambia il fingerprint; una nuova scelta `UseSource` può quindi essere applicata alla destinazione aggiornata. I test sintetici coprono entrambe le sequenze e il riepilogo è registrato nel [piano Fase 4](audit/KEEPASS_PHASE_4_PLAN.md).

La [PR #271](https://github.com/FuryGamingASD/SQLitePass/pull/271) è integrata in `8f7cd5e`. Per verificare una ripetizione, ricreare il piano sulle stesse copie e scegliere di nuovo la destinazione. Il risultato atteso è `AlreadyApplied=true`, con snapshot identico e un solo record di audit. Il Core ricontrolla lo snapshot prima di restituire questo esito. Se la destinazione cambia dopo il confronto occorre ricreare il piano. I vecchi record senza fingerprint restano leggibili e non forniscono la prova del contenuto risultante.

La chiusura del dialogo annulla un confronto in corso e rilascia gli snapshot in memoria. Durante la transazione di scrittura il dialogo non può essere chiuso fino alla conclusione. Dopo un merge riuscito la finestra di destinazione ricarica la vista; base e sorgente restano invariate.

## Compatibilità e limiti

La funzione conserva il vault Format 2 e `PRAGMA user_version=2`. I client SQLitePass meno recenti continuano a leggere il payload. Le scelte di struttura restano soggette ai limiti del client che apre il file. Conservare una copia verificata prima di distribuire una copia modificata a client meno recenti.

Il merge locale non fornisce un protocollo per condivisioni di rete, URL o provider remoti. Timeout di rete, revoca, caricamenti parziali e sostituzione remota appartengono alla casella 4.5 del [piano Fase 4](audit/KEEPASS_PHASE_4_PLAN.md). Nessuna atomicità tra file SQLite attivi su un filesystem remoto viene dichiarata.

Vedi anche [finestre e vault recenti](RECENT_VAULTS.md), [backup e recupero](BACKUP_AND_RECOVERY.md) e il [registro di compatibilità](audit/KEEPASS_PARITY.md).
