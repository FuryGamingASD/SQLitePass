# Impostazioni predefinite del vault

Le nuove voci standard usano il nome utente del vault e l’eventuale profilo locale del [generatore](PASSWORD_GENERATOR.md). I draft da modello mantengono i valori del modello, anche vuoti, e non applicano la generazione automatica.

La finestra **Impostazioni predefinite del vault** raccoglie nome e descrizione del database, il nome utente per le nuove voci, i default del gruppo radice per Auto-Type e ricerca e i limiti di conservazione della cronologia. KeePass espone queste opzioni nei [parametri del database](https://keepass.info/help/v2/dbsettings.html), la cronologia nella [scheda dell’editor voce](https://keepass.info/help/v2/entry.html) e le regole del gruppo nell’[help della ricerca](https://keepass.info/help/base/search.html) e dell’[Auto-Type](https://keepass.info/help/base/autotype.html).

## Impostare i default

- In WPF, selezionare **Impostazioni predefinite del vault** nella barra degli strumenti oppure nel menu File.
- In Avalonia, selezionare il pulsante delle impostazioni predefinite nella barra superiore mentre il vault è sbloccato.
- Impostare il nome del database fino a 1.024 unità UTF-16. Il nome appare nel titolo della finestra mentre il vault è sbloccato. Lasciarlo vuoto per usare il titolo dell’applicazione.
- Inserire una descrizione del database fino a 16.384 unità UTF-16. Lasciare vuoto il campo per cancellarla.
- Inserire il nome utente per le nuove voci e scegliere **Salva**. Lasciare vuoto il campo per rimuoverlo. Il limite è 1.024 unità UTF-16.
- Specificare, se serve, una sequenza Auto-Type predefinita della radice fino a 4.096 caratteri.
- Per Auto-Type e ricerca scegliere **Eredita**, **Attivato** o **Disattivato**. Il gruppo radice costituisce il default del vault. I sottogruppi possono ereditare la regola più vicina o impostare un proprio override.
- Impostare il numero massimo di revisioni storiche e la dimensione massima per voce. **Senza limiti** disattiva ciascun limite. Il valore predefinito è 10 revisioni o 6 MiB per voce.

Il nome del database è un metadato leggibile nell’intestazione del vault e resta visibile solo nel titolo della finestra sbloccata. La descrizione e il nome utente vengono cifrati separatamente. Il nome utente viene copiato nei draft delle nuove voci standard. Le voci esistenti non vengono aggiornate e la creazione da modello mantiene i valori del modello. La sequenza Auto-Type viene ereditata solo quando una voce non specifica una sequenza, e le associazioni per finestra mantengono la precedenza documentata nella [guida Auto-Type](GROUP_AUTOTYPE_DEFAULTS.md). I nuovi limiti vengono applicati alla successiva scrittura di ciascuna voce, conservando le revisioni più recenti. Nei nuovi vault creati da KDBX, WPF e Avalonia indicano la stima KeePass accanto al limite in MiB. Gli altri vault conservano la misura in byte UTF-8 del JSON, inclusi gli allegati codificati. Modificare la soglia mantiene il [criterio di misura del vault](ENTRY_HISTORY_RETENTION.md). I valori globali supportati vengono conservati in KDBX e nell’export XML.

## Protezione e interoperabilità

SQLitePass cifra separatamente descrizione e nome utente, perché l’intestazione che contiene il nome del database è leggibile. Le proprietà della radice sono conservate nel payload cifrato del gruppo. Le impostazioni della finestra vengono salvate in un’unica transazione con controllo della revisione della radice. Una sessione concorrente che abbia già modificato il gruppo causa un conflitto senza aggiornare soltanto una parte delle impostazioni. I campi opzionali restano assenti quando sono vuoti o valgono i default, preservando la serializzazione autenticata dei vault Format 2 preesistenti. Non viene introdotto alcun campo di schema o migrazione.

KDBX conserva nome, descrizione, nome utente predefinito e limiti di cronologia nel round-trip verso un nuovo vault SQLitePass. L’importazione KeePass XML continua a unire voci in un vault già esistente e non sostituisce i metadati globali del destinatario. L’export XML include nome, descrizione e nome utente predefinito insieme ai limiti di cronologia. Le regole esplicite della radice sorgente restano inapplicate per evitare modifiche alle voci preesistenti. Le regole dei sottogruppi materializzati sono gestite secondo i limiti descritti nella guida di import/export.

## Verifica

I test verificano scrittura atomica, rifiuto di revisioni obsolete, persistenza del nome dopo chiusura e riapertura, possibilità di cancellarlo, cifratura della descrizione, limiti dimensionali, rekey e round-trip KDBX/XML. I test UI coprono salvataggio Avalonia, caricamento dei metadati e titolo in entrambe le UI, incluso il ripristino del titolo dell’app quando il vault viene bloccato. I vault creati in versioni precedenti si aprono senza migrazione.
