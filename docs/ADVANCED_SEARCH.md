# Ricerca avanzata

Nella barra rapida, separare i termini con spazi, usare le virgolette per le frasi e il prefisso `-` per escludere un termine. Per una regex racchiudere l’espressione tra `//`, ad esempio `//^VPN[0-9]+$//`. La barra rapida usa i campi predefiniti e resta indipendente dalle opzioni della ricerca avanzata. Le regex usano i limiti descritti sotto. Un’espressione non valida svuota i risultati precedenti e mostra un messaggio finché viene corretta.

In WPF e Avalonia, aprire **Ricerca avanzata** dalla barra dei filtri. Selezionare i campi, la modalità, l’ambito e l’opzione per distinguere le maiuscole. La ricerca si combina con i filtri esistenti per tag e scadenza. **Ignora le impostazioni di ricerca dei gruppi** include i gruppi per cui la ricerca è disattivata. **Ripristina filtri** torna alla ricerca rapida.

## Espressioni

- L’espressione semplice richiede tutti i termini inclusi. Le virgolette raggruppano le parole e il prefisso `-` esclude un termine. Per esempio, `"Web Server" produzione -test` cerca una frase e una parola, escludendo le voci che contengono “test” nei campi selezionati.
- La modalità regolare cerca una corrispondenza in almeno un campo selezionato. Per esempio, `^alpha[0-9]+$` trova il valore completo. Usa il motore .NET con `NonBacktracking` e un timeout di 200 ms. Lookaround e riferimenti all’indietro vengono rifiutati.
- La modalità **XPath** valuta XPath 1.0 su una proiezione KeePass bounded dell’intero snapshot autenticato. Il documento contiene gruppi, sottogruppi e voci dirette, quindi `position()`, `preceding-sibling` e `following-sibling` vedono i fratelli presenti nel vault. L’insieme restituito viene poi intersecato con cestino, ambito, scadenza, tag e policy di ricerca dei gruppi. La selezione dei campi si applica anche a XPath: password, valori personalizzati protetti, cronologia e contenuti degli allegati entrano soltanto con selezione esplicita. Sono disponibili i nodi KeePass rappresentabili, tra cui `Entry`, `String/Key`, `String/Value`, `Binary/Key`, `Binary/Value`, `History`, `Times`, `Tags` e `Group/Name|Notes`; per esempio `//Entry[position() = 2]`, `//Entry[preceding-sibling::Entry]` o `//Group[contains(Notes, 'fleet')]/Entry`. Il documento è in memoria e non abilita `document()` o resolver esterni. Sono disponibili `kp:matches(input, pattern, flags)` e `kp:string-compare(a, b, language, options)`; gli argomenti finali sono facoltativi. Gli errori di sintassi e di valutazione sono errori di input.
- `kp:matches` accetta `s` (punto comprensivo di a capo), `m` (ancoraggi su più righe), `i` (senza distinzione di maiuscole), `x` (spazi nel pattern ignorati) e `q` (pattern letterale). Il motore non supporta lookaround e riferimenti all’indietro. `kp:string-compare` accetta una lingua come `it-IT` e le opzioni `u` (maiuscole prima) e `i` (senza distinzione di maiuscole); una lingua vuota usa la cultura corrente. Per esempio `//Entry[kp:matches(String[Key='Title']/Value, '^vpn', 'i')]`.
- I nodi selezionati vengono associati alle voci correnti senza inserire ID interni o annotazioni nel documento XPath. Una selezione del solo gruppo non restituisce voci. Per esempio `//Group[Name='Work']/Group[Name='VPN']/Entry` trova le voci direttamente nel sottogruppo. La catena include nomi, note, tag, UUID, icone, tempi, regole e dati personalizzati. Le espressioni scalari come `count(//Entry/History/Entry) > 0` restano supportate.
- L’ambito comprende tutte le voci della vista corrente oppure soltanto quelle direttamente nel gruppo selezionato. Il cestino rimane separato dalle voci attive. I sottogruppi non sono inclusi nell’ambito del singolo gruppo.

Per impostazione iniziale, le ricerche rispettano la proprietà di gruppo KeePass `EnableSearching`, risolta dal gruppo della voce verso la radice. Il valore predefinito è attivo. La visualizzazione normale delle cartelle non viene nascosta da questa proprietà. L’opzione **Ignora le impostazioni di ricerca dei gruppi** consente una ricerca esplicita che le include.

## Campi KeePass aggiuntivi

La ricerca avanzata può selezionare il nome del gruppo diretto, il percorso completo dalla radice e l’UUID della voce. Il percorso usa un nome per riga, come KeePass. L’UUID è rappresentato da 32 cifre esadecimali senza separatori e usa l’identità KeePass importata quando disponibile. Le opzioni non cambiano i campi predefiniti dei profili esistenti.

La ricerca rapida e quella avanzata considerano ogni tag della voce e dei gruppi antenati separatamente. Una regex come `^fleet$` trova un tag ereditato `fleet`. Per cercare nelle note del gruppo è disponibile solo il gruppo diretto nelle modalità a campi. XPath può consultare anche gli antenati.

## Riservatezza e limiti

Password, note del gruppo contenitore diretto e valori dei campi personalizzati protetti sono esclusi per impostazione iniziale. Occorre selezionarli esplicitamente. La ricerca per campo nelle note di gruppo considera solo il gruppo diretto. XPath può consultare anche gli antenati. I termini avanzati rimangono nella memoria della sessione e il campo principale mostra soltanto lo stato della ricerca. Il dialogo disabilita la cronologia di annullamento del testo. Le stringhe gestite possono comunque restare in memoria fino alla raccolta da parte del runtime.

La scansione usa le pagine e la verifica d’integrità esistenti. I valori personalizzati usati per cercare vengono rimossi dalle righe restituite. Le password cercate vengono rimosse dalla griglia dopo il confronto, salvo il temporaneo necessario all’ordinamento per password. I cursori sono legati alla query e allo snapshot autenticato mediante un codice di autenticazione con chiave effimera di processo. Una modifica al vault o alla query invalida il cursore.

La ricerca avanzata può includere esplicitamente icone, colori, date, URL override, dati personalizzati della voce o dei gruppi e impostazioni dei gruppi. Può includere i **nomi degli allegati**, il loro **contenuto** e i valori standard della **cronologia**. Nelle modalità semplice e regex, il contenuto degli allegati viene interpretato come UTF-8 fino ai primi 4 MiB per allegato. In XPath, `Binary/Value` contiene invece i bytes selezionati codificati Base64, e l’allegato viene rifiutato se supera il limite di 4 MiB. La cronologia espone i cinque campi standard e la data di modifica, senza il JSON interno dello snapshot o i campi personalizzati.

## Profili persistenti

WPF e Avalonia consentono di salvare, caricare e rimuovere profili nominati dalla barra dei filtri. Un profilo include testo, opzioni di ricerca avanzata, tag, scadenza, ordinamento e direzione. I profili sono preferenze locali dell’applicazione, non dati del vault e non vengono esportati in KDBX/XML. Il testo salvato può contenere termini sensibili: viene mantenuto solo nelle impostazioni locali dell’utente e non deve essere considerato un archivio segreto.

Il nome è limitato a 64 unità UTF-16, il testo di ricerca a 4.096 e il tag a 256; sono conservati al massimo 50 profili. Nomi duplicati non distinguono maiuscole e minuscole e il salvataggio sostituisce il profilo esistente. Profili malformati presenti nelle vecchie impostazioni vengono ignorati, mentre espressioni regolari e opzioni non valide vengono rifiutate prima della persistenza.

Le espressioni e i termini sono limitati a 4.096 unità UTF-16 e 64 termini semplici. La ricerca XPath completa è limitata a 100.000 voci, 10.000 gruppi, 64 livelli, 64 MiB di testo aggregato, 1.000.000 valori testuali e 6.291.456 unità UTF-16 per valore. Restano i limiti di 256 revisioni, 256 campi personalizzati e 4 MiB di byte per allegato. Il matcher unitario per una singola voce conserva il budget di 8 MiB e 16.384 valori. Il superamento dei limiti produce un errore di input e non marca il vault come non scrivibile. `kp:matches` usa regex non-backtracking con timeout di 200 ms. Il test `KeePassSearchHelpExamplesUseSelectedBoundedFields` esercita nove esempi della [guida KeePass](https://keepass.info/help/base/search.html), inclusi icona, date, confronto di date, campo personalizzato, nome allegato, colore, tag, cronologia e note del gruppo. I test XPath aggiuntivi coprono posizioni, assi tra fratelli, legacy Format 2 e round-trip dell’ordine in Format 2, KDBX e XML KeePass 1.x/2.x.

L’ordine esplicito importato da KeePass è conservato nel payload cifrato Format 2 come campo opzionale. KDBX e XML KeePass 1.x/2.x importano e riesportano l’ordine diretto delle voci. I vault esistenti non vengono migrati. Le voci prive del campo, incluse quelle legacy, usano un ordinamento deterministico su `CreatedAt` e UUID autenticati. SQLite `rowid` non viene usato come ordine KeePass. Quando un gruppo è privo di ordine completo, l’export usa il fallback per tutte le sue voci.

La verifica indipendente dei casi di gerarchia usa `scripts/Verify-KeePassXPathInterop.ps1` con Windows PowerShell 5.1 e il percorso di KeePass.exe. La verifica dei campi usa `scripts/Verify-KeePassSearchFieldsInterop.ps1`. Entrambi gli script richiedono KeePass desktop e usano esclusivamente dati sintetici. I test Core verificano il documento multi-voce e il round-trip dell’ordine, ma non sostituiscono le verifiche GUI con KeePass 2.61.1 e 2.62. Le sei combinazioni GUI KDBX restano pendenti.

## Matrice di verifica della Fase 1

| Contratto | Prove automatiche |
| --- | --- |
| Campi standard, campi personalizzati e protetti, termini inclusi ed esclusi, ambito | AdvancedEntrySearchTests.cs, QuickEntrySearchTests.cs |
| Filtri combinati, scadenze, tag esatti ereditati, gruppi e UUID | VaultFilterTests.cs, AdvancedEntrySearchTests.cs, VaultBrowsingTests.cs |
| Cestino e discendenti, esclusione dalle ricerche normali | RecycleHierarchyTests.cs, VaultBrowsingTests.cs |
| XPath, funzioni KeePass, regex e sintassi invalida senza vault in sola lettura | EntryXPathFunctionTests.cs, AdvancedEntrySearchTests.cs, QuickEntrySearchTests.cs |
| Confronto indipendente di campi e gerarchia XPath | Verify-KeePassSearchFieldsInterop.ps1, Verify-KeePassXPathInterop.ps1 |
| Pagine avanti/indietro, ordinamento, cursori e snapshot | VaultBrowsingTests.cs, VaultFilterTests.cs |
| Selezione tra pagine, Ctrl+A, cambio query e aggiornamento esterno | AvaloniaVaultTests.SharedDesktopBatchEditorKeepsSelectionAcrossPages |
| Lock e pulizia di righe e selezione | AvaloniaVaultTests.SharedDesktopRejectsBadCredentialsAndClearsThePageOnLock, SessionVerification |
| Conflitto e atomicità del batch | EntryBatchEditTests.BatchSaveConflictLeavesEarlierEntryUnchanged |

La selezione tra pagine resta valida per la stessa query e lo stesso snapshot. Un aggiornamento esterno invalida tutta la selezione. Dopo un HOTP generato localmente si può riselezionare solo la voce con la revisione appena salvata e riletta. Un cambio query o il lock elimina la selezione.

XPath valuta una proiezione bounded del documento completo dello snapshot autenticato e rispetta la selezione dei campi. Posizioni e assi tra fratelli sono coperti da regressioni permanenti. I record legacy senza ordine esplicito usano `CreatedAt` e UUID autenticati, senza inferenza da `rowid`. Il risultato di un insieme di nodi deve appartenere a una voce corrente o al suo storico; sono ammessi anche risultati scalari. Il limite è 6.291.456 unità UTF-16 per valore, 64 MiB aggregati, 1.000.000 valori, 100.000 voci, 10.000 gruppi, 256 campi personalizzati, 256 revisioni, 4 MiB di byte per allegato e 64 livelli di gruppo. Lo storico proiettato contiene i cinque campi standard e la data di modifica. I nomi e, su selezione esplicita, i bytes Base64 degli allegati sono presenti. I resolver esterni e le funzioni non supportate sono rifiutati.

Le regex usano il motore non-backtracking con timeout di 200 ms e rifiutano lookaround e backreference. La ricerca per campi nello storico comprende i cinque campi standard. Il contenuto testuale degli allegati è limitato ai primi 4 MiB. I confronti indipendenti coprono i casi rappresentabili con queste regole.
