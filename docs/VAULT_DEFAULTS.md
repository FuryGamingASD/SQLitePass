# Valori predefiniti del vault

SQLitePass supporta il nome utente predefinito per le nuove voci, corrispondente all’impostazione omonima di KeePass. Il riferimento KeePass descrive il valore nella [finestra di modifica della voce](https://keepass.info/help/v2/entry.html).

## Impostare il nome utente

- In WPF, selezionare **Nome utente predefinito** nella barra degli strumenti oppure nel menu File.
- In Avalonia, selezionare **Nome utente predefinito** nella barra superiore mentre il vault è sbloccato.
- Inserire il nome utente e scegliere **Salva**. Lasciare il campo vuoto per rimuovere il valore predefinito.

Il valore viene copiato nei draft delle nuove voci standard. Le voci esistenti non vengono aggiornate. La creazione da modello mantiene i valori del modello. Il limite è 1.024 unità UTF-16.

## Protezione e interoperabilità

Il valore non viene scritto in chiaro nel file SQLite. Il metadata del vault contiene la forma cifrata, legata all’identificatore del vault e autenticata con il manifest esistente. La rotazione della credenziale lo decifra e lo protegge con la nuova chiave. Vault creati da versioni precedenti, che non contengono questo campo, si aprono con valore vuoto e non richiedono migrazione.

L’importazione da KDBX conserva il nome utente predefinito KeePass nel nuovo vault SQLitePass. L’esportazione KDBX include l’impostazione del vault. Gli altri metadati globali KeePass e i valori predefiniti a livello di gruppo restano fuori da questa milestone.

## Verifica

I test verificano cifratura a riposo, riapertura, rimozione, limite di lunghezza, rotazione credenziale, precompilazione UI e passaggio KDBX. Il vault resta nel formato esistente.
