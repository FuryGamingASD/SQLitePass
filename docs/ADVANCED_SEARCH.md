# Ricerca avanzata

Nella barra rapida, separare i termini con spazi, usare le virgolette per le frasi e il prefisso `-` per escludere un termine. Per una regex racchiudere l’espressione tra `//`, ad esempio `//^VPN[0-9]+$//`. La barra rapida usa i campi predefiniti e resta indipendente dalle opzioni della ricerca avanzata. Le regex usano i limiti descritti sotto. Un’espressione non valida svuota i risultati precedenti e mostra un messaggio finché viene corretta.

In WPF e Avalonia, aprire **Ricerca avanzata** dalla barra dei filtri. Selezionare i campi, la modalità, l’ambito e l’opzione per distinguere le maiuscole. La ricerca si combina con i filtri esistenti per tag e scadenza. **Ignora le impostazioni di ricerca dei gruppi** include i gruppi per cui la ricerca è disattivata. **Ripristina filtri** torna alla ricerca rapida.

## Espressioni

- L’espressione semplice richiede tutti i termini inclusi. Le virgolette raggruppano le parole e il prefisso `-` esclude un termine. Per esempio, `"Web Server" produzione -test` cerca una frase e una parola, escludendo le voci che contengono “test” nei campi selezionati.
- La modalità regolare cerca una corrispondenza in almeno un campo selezionato. Per esempio, `^alpha[0-9]+$` trova il valore completo. Usa il motore .NET con `NonBacktracking` e un timeout di 200 ms. Lookaround e riferimenti all’indietro vengono rifiutati.
- La modalità **XPath** valuta XPath 1.0 sul contesto XML KeePass 2.x limitato alla voce corrente e alla catena dei suoi gruppi antenati. Sono disponibili i nodi `Entry`, `String/Key`, `String/Value`, `Binary/Key`, `History`, `Times`, `Tags` e `Group/Name|Notes`; per esempio `//Entry/String[(Key = 'Title') and contains(Value, 'VPN')]/..` oppure `//Group[contains(Notes, 'fleet')]/Entry`. Il documento è in memoria e non abilita `document()` o resolver esterni. Sono disponibili `kp:matches(input, pattern, flags)` e `kp:string-compare(a, b, language, options)`; gli argomenti finali sono facoltativi. Gli errori di sintassi e di valutazione sono errori di input.
- `kp:matches` accetta `s` (punto comprensivo di a capo), `m` (ancoraggi su più righe), `i` (senza distinzione di maiuscole), `x` (spazi nel pattern ignorati) e `q` (pattern letterale). Il motore non supporta lookaround e riferimenti all’indietro. `kp:string-compare` accetta una lingua come `it-IT` e le opzioni `u` (maiuscole prima) e `i` (senza distinzione di maiuscole); una lingua vuota usa la cultura corrente. Per esempio `//Entry[kp:matches(String[Key='Title']/Value, '^vpn', 'i')]`.
- I nodi selezionati devono appartenere alla voce corrente o alla sua cronologia. Una selezione del solo gruppo non restituisce voci. Per esempio `//Group[Name='Work']/Group[Name='VPN']/Entry` trova le voci direttamente nel sottogruppo. La catena include nomi, note, tag, UUID, icone, tempi, regole e dati personalizzati. Le altre voci e i gruppi fratelli sono assenti, quindi conteggi e assi tra fratelli possono differire dal DOM completo KeePass. Per compatibilità restano supportate anche espressioni scalari come `count(//Entry/History/Entry) > 0`.
- L’ambito comprende tutte le voci della vista corrente oppure soltanto quelle direttamente nel gruppo selezionato. Il cestino rimane separato dalle voci attive. I sottogruppi non sono inclusi nell’ambito del singolo gruppo.

Per impostazione iniziale, le ricerche rispettano la proprietà di gruppo KeePass `EnableSearching`, risolta dal gruppo della voce verso la radice. Il valore predefinito è attivo. La visualizzazione normale delle cartelle non viene nascosta da questa proprietà. L’opzione **Ignora le impostazioni di ricerca dei gruppi** consente una ricerca esplicita che le include.

## Campi KeePass aggiuntivi

La ricerca avanzata può selezionare il nome del gruppo diretto, il percorso completo dalla radice e l’UUID della voce. Il percorso usa un nome per riga, come KeePass. L’UUID è rappresentato da 32 cifre esadecimali senza separatori e usa l’identità KeePass importata quando disponibile. Le opzioni non cambiano i campi predefiniti dei profili esistenti.

La ricerca rapida e quella avanzata considerano ogni tag della voce e dei gruppi antenati separatamente. Una regex come `^fleet$` trova un tag ereditato `fleet`. Per cercare nelle note del gruppo è disponibile solo il gruppo diretto nelle modalità a campi. XPath può consultare anche gli antenati.

## Riservatezza e limiti

Password, note del gruppo contenitore diretto e valori dei campi personalizzati protetti sono esclusi per impostazione iniziale. Occorre selezionarli esplicitamente. La ricerca per campo nelle note di gruppo considera solo il gruppo diretto. XPath può consultare anche gli antenati. I termini avanzati rimangono nella memoria della sessione e il campo principale mostra soltanto lo stato della ricerca. Il dialogo disabilita la cronologia di annullamento del testo. Le stringhe gestite possono comunque restare in memoria fino alla raccolta da parte del runtime.

La scansione usa le pagine e la verifica d’integrità esistenti. I valori personalizzati usati per cercare vengono rimossi dalle righe restituite. Le password cercate vengono rimosse dalla griglia dopo il confronto, salvo il temporaneo necessario all’ordinamento per password. I cursori sono legati alla query e allo snapshot autenticato mediante un codice di autenticazione con chiave effimera di processo. Una modifica al vault o alla query invalida il cursore.

La ricerca avanzata può includere esplicitamente i **nomi degli allegati**, il loro **contenuto testuale** e i valori standard della **cronologia della voce**. Il contenuto degli allegati viene interpretato come UTF-8 bounded fino ai primi 4 MiB per allegato; gli allegati binari o la parte oltre il limite non sono una prova di corrispondenza. La cronologia cerca titolo, nome utente, password, URL e note delle revisioni precedenti, ma non il JSON interno di snapshot o i campi personalizzati.

## Profili persistenti

WPF e Avalonia consentono di salvare, caricare e rimuovere profili nominati dalla barra dei filtri. Un profilo include testo, opzioni di ricerca avanzata, tag, scadenza, ordinamento e direzione. I profili sono preferenze locali dell’applicazione, non dati del vault e non vengono esportati in KDBX/XML. Il testo salvato può contenere termini sensibili: viene mantenuto solo nelle impostazioni locali dell’utente e non deve essere considerato un archivio segreto.

Il nome è limitato a 64 unità UTF-16, il testo di ricerca a 4.096 e il tag a 256; sono conservati al massimo 50 profili. Nomi duplicati non distinguono maiuscole e minuscole e il salvataggio sostituisce il profilo esistente. Profili malformati presenti nelle vecchie impostazioni vengono ignorati, mentre espressioni regolari e opzioni non valide vengono rifiutate prima della persistenza.

Il limite è di 4.096 unità UTF-16, 64 termini semplici, 4 MiB di contenuto testuale esaminato per allegato e 8.388.608 unità UTF-16 di testo e 16.384 valori nel documento XPath sintetico. Le espressioni regolari XPath hanno un limite di 4.096 unità UTF-16 e un timeout di 200 ms. XPath limita ogni valore a 1.048.576 unità UTF-16, lo storico a 256 revisioni e i campi personalizzati a 256 elementi; i bytes binari non vengono convertiti nel documento XPath. La ricerca comprende le voci correnti, storico e allegati quando richiesti, mentre XPath usa il proprio documento XML bounded e ignora la selezione dei campi. I bytes degli allegati, i valori della cronologia e i campi personalizzati vengono cancellati prima che la pagina dei risultati lasci la lettura autenticata. Il comportamento di riferimento è documentato nella [guida KeePass](https://keepass.info/help/base/search.html).

La verifica indipendente dei casi di gerarchia usa `scripts/Verify-KeePassXPathInterop.ps1` con Windows PowerShell 5.1 e il percorso di KeePass.exe. Il test crea esclusivamente dati sintetici in memoria.
La verifica dei campi di ricerca usa `scripts/Verify-KeePassSearchFieldsInterop.ps1` con Windows PowerShell 5.1 e il percorso di KeePass.exe. Il test crea esclusivamente dati sintetici in memoria.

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

XPath valuta un documento sintetico per voce con la catena degli antenati. Gruppi fratelli e altre voci sono assenti, quindi conteggi, posizioni e assi possono differire da KeePass. Il risultato di un insieme di nodi deve appartenere alla voce o al suo storico; sono ammessi anche risultati scalari. Il documento limita ogni valore a 1.048.576 unità UTF-16, il testo totale a 8.388.608, i valori a 16.384, i campi custom a 256 e le revisioni a 256. Lo storico proiettato contiene i cinque campi standard e la data di modifica. I nomi degli allegati sono presenti, i bytes non vengono inseriti nel documento XML. I resolver esterni e le funzioni non supportate sono rifiutati.

Le regex usano il motore non-backtracking con timeout di 200 ms e rifiutano lookaround e backreference. La ricerca per campi nello storico comprende i cinque campi standard. Il contenuto testuale degli allegati è limitato ai primi 4 MiB. I confronti indipendenti coprono i casi rappresentabili con queste regole.
