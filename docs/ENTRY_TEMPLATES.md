# Modelli di voce

SQLitePass consente di usare le voci di un gruppo come modelli, inclusi i suoi sottogruppi. Il gruppo scelto è identificato da una stella nell’albero.

## Utilizzo

1. Crea un gruppo e aggiungi le voci da usare come modelli. Evita credenziali reali nei modelli.
2. Seleziona il gruppo e usa **Imposta o rimuovi gruppo modelli** nel menu Modifica di WPF, in Strumenti → Cartelle e gruppi di Avalonia o nel menu contestuale del gruppo. La conferma sostituisce l’eventuale gruppo precedente. Ripeti sul gruppo attivo per rimuovere la designazione.
3. Seleziona un gruppo di destinazione esterno al gruppo modelli e al cestino.
4. Usa **Nuova voce da modello** nel menu File, scegli una voce e modifica il draft. La voce viene salvata solo quando confermi l’editor.

Il draft copia campi, password, allegati e associazioni Auto-Type. Riceve nuovi identificatori per la voce e i suoi elementi, nuove date di creazione e nessuna cronologia. Il modello originale rimane invariato. La selezione mostra titolo, nome utente e identificatore, senza password. La revisione del modello viene verificata prima di aprire il draft. La selezione accetta fino a 1.000 voci.

## Compatibilità

Il contrassegno è memorizzato nel payload cifrato del gruppo. I vault esistenti non richiedono migrazioni. È consentito un solo gruppo modelli, distinto dalla radice e dal cestino. Eliminare il gruppo elimina anche la designazione.

L’import KDBX conserva il gruppo modelli attivo e i suoi antenati, anche se vuoti. L’export KDBX 4.1 e XML KeePass 2.x scrive il riferimento al gruppo. L’import XML generico conserva le voci e i percorsi, mentre la designazione del gruppo va impostata manualmente. Un riferimento KDBX alla radice, al cestino o a un gruppo assente viene segnalato come non supportato.

La guida KeePass descrive il comportamento di riferimento nella sezione [Templates](https://keepass.info/help/v2/dbsettings.html).
