# Impostazioni predefinite del vault

Le nuove voci standard usano il nome utente del vault e l’eventuale profilo locale del [generatore](PASSWORD_GENERATOR.md). I draft da modello mantengono i valori del modello, anche vuoti, e non applicano la generazione automatica.

La finestra **Impostazioni predefinite del vault** raccoglie nome e descrizione del database, il nome utente per le nuove voci, i default del gruppo radice per Auto-Type e ricerca, i limiti di conservazione della cronologia, la policy KeePass di cambio della credenziale principale, `MaintenanceHistoryDays`, il colore del database e i cinque default KeePass `MemoryProtection`. KeePass espone queste opzioni nei [parametri del database](https://keepass.info/help/v2/dbsettings.html), la policy della master key nell’[help delle chiavi](https://keepass.info/help/base/keys.html), la cronologia nella [scheda dell’editor voce](https://keepass.info/help/v2/entry.html) e le regole del gruppo nell’[help della ricerca](https://keepass.info/help/base/search.html) e dell’[Auto-Type](https://keepass.info/help/base/autotype.html).

## Impostare i default

- In WPF, selezionare **Impostazioni predefinite del vault** nella barra degli strumenti oppure nel menu File.
- In Avalonia, selezionare il pulsante delle impostazioni predefinite nella barra superiore mentre il vault è sbloccato.
- Impostare il nome del database fino a 1.024 unità UTF-16. Il nome appare nel titolo della finestra mentre il vault è sbloccato. Lasciarlo vuoto per usare il titolo dell’applicazione.
- Inserire una descrizione del database fino a 16.384 unità UTF-16. Lasciare vuoto il campo per cancellarla.
- Inserire il nome utente per le nuove voci e scegliere **Salva**. Lasciare vuoto il campo per rimuoverlo. Il limite è 1.024 unità UTF-16.
- Specificare, se serve, una sequenza Auto-Type predefinita della radice fino a 4.096 caratteri.
- Per Auto-Type e ricerca scegliere **Eredita**, **Attivato** o **Disattivato**. Il gruppo radice costituisce il default del vault. I sottogruppi possono ereditare la regola più vicina o impostare un proprio override.
- Impostare il numero massimo di revisioni storiche e la dimensione massima per voce. **Senza limiti** disattiva ciascun limite. Il valore predefinito è 10 revisioni o 6 MiB per voce.
- Impostare `MaintenanceHistoryDays` da 0 a 365000 giorni e il colore database vuoto o nel formato `#RRGGBB`. La schermata di manutenzione propone i giorni del database e consente di inserire un valore diverso per l’operazione corrente. Zero elimina tutte le revisioni precedenti alla data corrente.
- Selezionare i default `ProtectTitle`, `ProtectUserName`, `ProtectPassword`, `ProtectURL` e `ProtectNotes`. Si applicano ai soli campi compatibili delle nuove voci standard. Le voci preesistenti non vengono riscritte. I marker dei campi personalizzati si configurano sui singoli valori e i binary allegati hanno un’opzione KeePass `Protected` per l’export KDBX.
- Impostare dopo quanti giorni raccomandare o imporre il cambio della credenziale principale. `-1` significa mai e `0` significa subito. Attivare **Forza al prossimo accesso** per richiedere un solo cambio alla successiva apertura.

Il nome del database è un metadato leggibile nell’intestazione del vault e resta visibile solo nel titolo della finestra sbloccata. La descrizione e il nome utente vengono cifrati separatamente. Il nome utente viene copiato nei draft delle nuove voci standard. Le voci esistenti non vengono aggiornate e la creazione da modello mantiene i valori del modello. La sequenza Auto-Type viene ereditata solo quando una voce non specifica una sequenza, e le associazioni per finestra mantengono la precedenza documentata nella [guida Auto-Type](GROUP_AUTOTYPE_DEFAULTS.md). I nuovi limiti vengono applicati alla successiva scrittura di ciascuna voce, conservando le revisioni più recenti. Nei nuovi vault creati da KDBX, WPF e Avalonia indicano la stima KeePass accanto al limite in MiB. Gli altri vault conservano la misura in byte UTF-8 del JSON, inclusi gli allegati codificati. Modificare la soglia mantiene il [criterio di misura del vault](ENTRY_HISTORY_RETENTION.md). I valori globali supportati vengono conservati in KDBX e nell’export XML.

## Cambio della credenziale principale

I campi **Raccomanda dopo** e **Obbliga dopo** seguono i metadata KeePass `MasterKeyChangeRec` e `MasterKeyChangeForce`. Entrambi accettano `-1` per non applicare una soglia e `0` per applicarla immediatamente. SQLitePass confronta il tempo UTC trascorso dalla data KeePass `MasterKeyChanged`; una data futura o assente non fa scattare una soglia. Se sono scadute entrambe, l’obbligo prevale. Una raccomandazione propone il cambio e può essere rifiutata. Un cambio obbligatorio deve riuscire prima che i dati del vault vengano mostrati. L’annullamento lascia il vault bloccato.

**Forza al prossimo accesso** corrisponde a `MasterKeyChangeForceOnce`. Resta impostata se l’utente annulla o il rekey fallisce. Un rekey riuscito aggiorna `MasterKeyChanged` e azzera il flag monouso. Le preferenze sono per-vault e vengono conservate nell’interchange KDBX e XML.

## Protezione e interoperabilità

SQLitePass cifra separatamente descrizione e nome utente, perché l’intestazione che contiene il nome del database è leggibile. Le proprietà della radice sono conservate nel payload cifrato del gruppo. Le impostazioni vengono caricate da uno snapshot autenticato minimo e salvate in un’unica transazione con controllo dello snapshot e revisione della radice. Una sessione concorrente che abbia cambiato metadati o gruppo causa un conflitto senza applicare solo una parte delle impostazioni. I campi opzionali restano assenti quando sono vuoti o valgono i default, preservando la serializzazione autenticata dei vault Format 2 preesistenti. Non viene introdotto alcun campo di schema o migrazione. Le scritture parziali di metadata conservano i valori non specificati; l’import KDBX può sostituire esplicitamente l’intero insieme.

KDBX conserva nome, descrizione, nome utente predefinito e limiti di cronologia nel round-trip verso un nuovo vault SQLitePass. L’importazione KeePass XML continua a unire voci in un vault già esistente e non sostituisce i metadati globali del destinatario. L’export XML include nome, descrizione e nome utente predefinito insieme ai limiti di cronologia. Le regole esplicite della radice sorgente restano inapplicate per evitare modifiche alle voci preesistenti. Le regole dei sottogruppi materializzati sono gestite secondo i limiti descritti nella guida di import/export.

## Limiti di database e protezione

I cinque default globali `MemoryProtection` marcano i campi standard KeePass. Il flag KDBX `Protected` degli allegati binari è distinto e indica che il binary deve usare il flusso KeePass protetto per la memoria del processo; l’interchange XML non lo rappresenta. Questi flag non garantiscono la protezione della memoria gestita .NET di SQLitePass. SQLitePass cifra il payload del vault a riposo e non promette di cancellare tutte le copie immutabili delle stringhe. I marker dei campi personalizzati si modificano per singolo valore. Non viene inventato un marker per oggetti che KeePass non modella come protetti. Il vault nativo usa AES-256-GCM e Argon2id; la scelta di cifrario, KDF e compressione dei database KeePass si applica al boundary KDBX. Il catalogo mantiene separato il quesito sul supporto di un eventuale KDF nativo aggiuntivo, che richiede un requisito esplicito e una valutazione Format 2.

## Verifica

I test verificano scrittura atomica, rifiuto di snapshot obsoleti, persistenza e rekey, template con valori intenzionalmente vuoti, nuovi default standard, zero giorni, impostazioni dopo riapertura e round-trip KDBX/XML. Test desktop sintetici controllano entrambi i dialoghi e i marker degli allegati. L’interoperabilità automatizzata KeePassLib/Core è registrata nel rapporto KDBX; l’apertura GUI con KeePass 2.61.1/2.62 resta esterna e non viene dichiarata superata. I vault Format 2 creati in versioni precedenti si aprono senza migrazione.
