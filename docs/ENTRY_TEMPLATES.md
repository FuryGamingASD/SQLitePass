# Modelli di voce

The Phase 1 template and creation-default contract is verified by #238, `EntryTemplateTests`, `VaultDefaultUserNameTests` and the KeePass template verifier. Database maintenance options remain tracked separately in the catalog and do not block this contract. The exact outstanding settings are `MaintenanceHistoryDays` and its use as the default age-prune threshold, `Color`, and the five `MemoryProtection` defaults. A native KDF beyond Argon2id belongs to the separate key-derivation item.

Le nuove voci standard applicano il nome utente del vault e, se configurato, il profilo locale di generazione automatica. Le voci da modello conservano esattamente i valori del modello, inclusi i campi vuoti. Copie e modelli ricevono un nuovo UUID KeePass al successivo export e azzerano utilizzo e navigazione.

SQLitePass consente di usare le voci di un gruppo come modelli, inclusi i suoi sottogruppi. Il gruppo scelto è identificato da una stella nell’albero.

## Utilizzo

1. Crea un gruppo e aggiungi le voci da usare come modelli. Evita credenziali reali nei modelli.
2. Seleziona il gruppo e usa **Imposta o rimuovi gruppo modelli** nel menu Modifica di WPF, in Strumenti → Cartelle e gruppi di Avalonia o nel menu contestuale del gruppo. La conferma sostituisce l’eventuale gruppo precedente. Ripeti sul gruppo attivo per rimuovere la designazione.
3. Seleziona un gruppo di destinazione esterno al gruppo modelli e al cestino.
4. Usa **Nuova voce da modello** nel menu File, scegli una voce e modifica il draft. La voce viene salvata solo quando confermi l’editor.

Il draft copia campi, password, allegati e associazioni Auto-Type. Riceve nuovi identificatori per la voce e i suoi elementi, nuove date di creazione e nessuna cronologia. Il modello originale rimane invariato. La selezione mostra titolo, nome utente e identificatore, senza password. La revisione del modello viene verificata prima di aprire il draft. La selezione accetta fino a 1.000 voci.

## Compatibilità

Il contrassegno è memorizzato nel payload cifrato del gruppo. I vault esistenti non richiedono migrazioni. È consentito un solo gruppo modelli, distinto dalla radice e dal cestino. Eliminare il gruppo elimina anche la designazione.

L’import e l’export KDBX conservano il gruppo modelli attivo e i suoi antenati, anche se vuoti. KeePass 2.61.1 ha aperto un export KDBX sintetico e verificato il riferimento al gruppo previsto e i dati del modello. L’export XML KeePass 2.x e l’import XML generico conservano anche la designazione. Durante l’import, il gruppo e i suoi antenati vengono creati sotto la cartella di destinazione e sostituiscono il gruppo modelli esistente. Una radice, un cestino o un riferimento XML duplicato o assente vengono segnalati nella schermata di conferma. L’import ignora la designazione non valida senza rimuovere quella esistente.

La guida KeePass descrive il comportamento di riferimento nella sezione [Templates](https://keepass.info/help/v2/dbsettings.html).

La verifica indipendente usa `SQLitePass.InteropVerifier create-export` con `--templates` e `scripts/Verify-KeePassRealInterop.ps1 -RequireTemplates`. I test `EntryTemplateTests` verificano anche UUID distinti, revisione, cancellazione e valori predefiniti.
