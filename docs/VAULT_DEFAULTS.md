# Impostazioni predefinite del vault

La finestra **Impostazioni predefinite del vault** raccoglie il nome utente per le nuove voci e i default del gruppo radice per Auto-Type e ricerca. KeePass espone il nome utente nei [parametri del database](https://keepass.info/help/v2/dbsettings.html) e le regole del gruppo nell’[help della ricerca](https://keepass.info/help/base/search.html) e dell’[Auto-Type](https://keepass.info/help/base/autotype.html).

## Impostare i default

- In WPF, selezionare **Impostazioni predefinite del vault** nella barra degli strumenti oppure nel menu File.
- In Avalonia, selezionare il pulsante delle impostazioni predefinite nella barra superiore mentre il vault è sbloccato.
- Inserire il nome utente per le nuove voci e scegliere **Salva**. Lasciare vuoto il campo per rimuoverlo. Il limite è 1.024 unità UTF-16.
- Specificare, se serve, una sequenza Auto-Type predefinita della radice fino a 4.096 caratteri.
- Per Auto-Type e ricerca scegliere **Eredita**, **Attivato** o **Disattivato**. Il gruppo radice costituisce il default del vault. I sottogruppi possono ereditare la regola più vicina o impostare un proprio override.

Il nome utente viene copiato nei draft delle nuove voci standard. Le voci esistenti non vengono aggiornate e la creazione da modello mantiene i valori del modello. La sequenza Auto-Type viene ereditata solo quando una voce non specifica una sequenza, e le associazioni per finestra mantengono la precedenza documentata nella [guida Auto-Type](GROUP_AUTOTYPE_DEFAULTS.md).

## Protezione e interoperabilità

SQLitePass salva il nome utente cifrato nel metadata autenticato e le proprietà della radice nel payload cifrato del gruppo. Le due modifiche vengono salvate in un’unica transazione, con controllo della revisione della radice. Una sessione concorrente che abbia già modificato il gruppo causa un conflitto senza aggiornare soltanto una parte delle impostazioni. Non viene introdotto alcun campo di schema o migrazione.

KDBX conserva le proprietà della radice e XML esporta le regole. Durante un’importazione XML in un vault già esistente, le regole esplicite della radice sorgente vengono segnalate e lasciate inapplicate per evitare modifiche alle voci preesistenti. Le regole dei sottogruppi materializzati sono gestite secondo i limiti descritti nella guida di import/export.

## Verifica

I test verificano scrittura atomica, rifiuto di revisioni obsolete, persistenza dopo la chiusura del provider e configurazione UI Avalonia. Il verificatore WPF controlla i campi del dialogo e lo include in 1.140 casi di layout sintetici. I vault creati in versioni precedenti si aprono senza migrazione.
