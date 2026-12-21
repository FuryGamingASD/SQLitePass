# Impostazioni predefinite del vault

La finestra **Impostazioni predefinite del vault** raccoglie il nome utente per le nuove voci, i default del gruppo radice per Auto-Type e ricerca e i limiti di conservazione della cronologia. KeePass espone queste opzioni nei [parametri del database](https://keepass.info/help/v2/dbsettings.html), la cronologia nella [scheda dell’editor voce](https://keepass.info/help/v2/entry.html) e le regole del gruppo nell’[help della ricerca](https://keepass.info/help/base/search.html) e dell’[Auto-Type](https://keepass.info/help/base/autotype.html).

## Impostare i default

- In WPF, selezionare **Impostazioni predefinite del vault** nella barra degli strumenti oppure nel menu File.
- In Avalonia, selezionare il pulsante delle impostazioni predefinite nella barra superiore mentre il vault è sbloccato.
- Inserire il nome utente per le nuove voci e scegliere **Salva**. Lasciare vuoto il campo per rimuoverlo. Il limite è 1.024 unità UTF-16.
- Specificare, se serve, una sequenza Auto-Type predefinita della radice fino a 4.096 caratteri.
- Per Auto-Type e ricerca scegliere **Eredita**, **Attivato** o **Disattivato**. Il gruppo radice costituisce il default del vault. I sottogruppi possono ereditare la regola più vicina o impostare un proprio override.
- Impostare il numero massimo di revisioni storiche e la dimensione massima per voce. **Senza limiti** disattiva ciascun limite. Il valore predefinito è 10 revisioni o 6 MiB per voce.

Il nome utente viene copiato nei draft delle nuove voci standard. Le voci esistenti non vengono aggiornate e la creazione da modello mantiene i valori del modello. La sequenza Auto-Type viene ereditata solo quando una voce non specifica una sequenza, e le associazioni per finestra mantengono la precedenza documentata nella [guida Auto-Type](GROUP_AUTOTYPE_DEFAULTS.md). I nuovi limiti vengono applicati alla successiva scrittura di ciascuna voce, conservando le revisioni più recenti. Il limite dimensionale conta i byte UTF-8 del modello JSON SQLitePass di ogni revisione, compresi snapshot e dati di allegati codificati. Il valore KDBX/XML viene preservato negli scambi, mentre la misura del payload SQLitePass può differire dalla stima interna di KeePass.

## Protezione e interoperabilità

SQLitePass salva il nome utente e i limiti della cronologia nel metadata autenticato e le proprietà della radice nel payload cifrato del gruppo. Le modifiche vengono salvate in un’unica transazione, con controllo della revisione della radice. Una sessione concorrente che abbia già modificato il gruppo causa un conflitto senza aggiornare soltanto una parte delle impostazioni. I campi opzionali della cronologia restano assenti quando valgono i default, preservando la serializzazione autenticata dei vault Format 2 preesistenti. Non viene introdotto alcun campo di schema o migrazione.

KDBX e XML conservano i limiti di cronologia durante l’esportazione. L’import KDBX applica le impostazioni del database sorgente al nuovo vault. Durante un’importazione XML in un vault già esistente, i limiti globali XML non sostituiscono quelli del vault di destinazione; le regole esplicite della radice sorgente vengono segnalate e lasciate inapplicate per evitare modifiche alle voci preesistenti. Le regole dei sottogruppi materializzati sono gestite secondo i limiti descritti nella guida di import/export.

## Verifica

I test verificano scrittura atomica, rifiuto di revisioni obsolete, persistenza dopo la chiusura del provider, limiti per numero e dimensione, rollback dei pruning falliti, interoperabilità KDBX/XML e configurazione UI Avalonia. Il verificatore WPF controlla i campi del dialogo. I vault creati in versioni precedenti si aprono senza migrazione.
