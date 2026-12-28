# Ricerca avanzata

Nella barra rapida, separare i termini con spazi, usare le virgolette per le frasi e il prefisso `-` per escludere un termine. Per una regex racchiudere l’espressione tra `//`, ad esempio `//^VPN[0-9]+$//`. La barra rapida usa i campi predefiniti e resta indipendente dalle opzioni della ricerca avanzata. Le regex usano i limiti descritti sotto. Un’espressione non valida svuota i risultati precedenti e mostra un messaggio finché viene corretta.

In WPF e Avalonia, aprire **Ricerca avanzata** dalla barra dei filtri. Selezionare i campi, la modalità, l’ambito e l’opzione per distinguere le maiuscole. La ricerca si combina con i filtri esistenti per tag e scadenza. **Ignora le impostazioni di ricerca dei gruppi** include i gruppi per cui la ricerca è disattivata. **Ripristina filtri** torna alla ricerca rapida.

## Espressioni

- L’espressione semplice richiede tutti i termini inclusi. Le virgolette raggruppano le parole e il prefisso `-` esclude un termine. Per esempio, `"Web Server" produzione -test` cerca una frase e una parola, escludendo le voci che contengono “test” nei campi selezionati.
- La modalità regolare cerca una corrispondenza in almeno un campo selezionato. Per esempio, `^alpha[0-9]+$` trova il valore completo. Usa il motore .NET con `NonBacktracking` e un timeout di 200 ms. Lookaround e riferimenti all’indietro vengono rifiutati.
- La modalità **XPath** valuta XPath 1.0 sul contesto XML KeePass 2.x bounded della voce corrente e del suo gruppo diretto. Sono disponibili i nodi `Entry`, `String/Key`, `String/Value`, `Binary/Key`, `History`, `Times`, `Tags` e `Group/Name|Notes`; per esempio `//Entry/String[(Key = 'Title') and contains(Value, 'VPN')]/..` oppure `//Group[contains(Notes, 'fleet')]/Entry`. Il documento è in memoria, non abilita `document()` o resolver esterni e non supporta le estensioni `kp:*`; gli errori di sintassi sono errori di input.
- L’ambito comprende tutte le voci della vista corrente oppure soltanto quelle direttamente nel gruppo selezionato. Il cestino rimane separato dalle voci attive. I sottogruppi non sono inclusi nell’ambito del singolo gruppo.

Per impostazione iniziale, le ricerche rispettano la proprietà di gruppo KeePass `EnableSearching`, risolta dal gruppo della voce verso la radice. Il valore predefinito è attivo. La visualizzazione normale delle cartelle non viene nascosta da questa proprietà. L’opzione **Ignora le impostazioni di ricerca dei gruppi** consente una ricerca esplicita che le include.

## Riservatezza e limiti

Password, note del gruppo contenitore diretto e valori dei campi personalizzati protetti sono esclusi per impostazione iniziale. Occorre selezionarli esplicitamente. Le note di gruppo non si estendono ai gruppi antenati. I termini avanzati rimangono nella memoria della sessione e il campo principale mostra soltanto lo stato della ricerca. Il dialogo disabilita la cronologia di annullamento del testo. Le stringhe gestite possono comunque restare in memoria fino alla raccolta da parte del runtime.

La scansione usa le pagine e la verifica d’integrità esistenti. I valori personalizzati usati per cercare vengono rimossi dalle righe restituite. Le password cercate vengono rimosse dalla griglia dopo il confronto, salvo il temporaneo necessario all’ordinamento per password. I cursori sono legati alla query e allo snapshot autenticato mediante un codice di autenticazione con chiave effimera di processo. Una modifica al vault o alla query invalida il cursore.

La ricerca avanzata può includere esplicitamente i **nomi degli allegati**, il loro **contenuto testuale** e i valori standard della **cronologia della voce**. Il contenuto degli allegati viene interpretato come UTF-8 bounded fino ai primi 4 MiB per allegato; gli allegati binari o la parte oltre il limite non sono una prova di corrispondenza. La cronologia cerca titolo, nome utente, password, URL e note delle revisioni precedenti, ma non il JSON interno di snapshot o i campi personalizzati.

## Profili persistenti

WPF e Avalonia consentono di salvare, caricare e rimuovere profili nominati dalla barra dei filtri. Un profilo include testo, opzioni di ricerca avanzata, tag, scadenza, ordinamento e direzione. I profili sono preferenze locali dell’applicazione, non dati del vault e non vengono esportati in KDBX/XML. Il testo salvato può contenere termini sensibili: viene mantenuto solo nelle impostazioni locali dell’utente e non deve essere considerato un archivio segreto.

Il nome è limitato a 64 unità UTF-16, il testo di ricerca a 4.096 e il tag a 256; sono conservati al massimo 50 profili. Nomi duplicati non distinguono maiuscole e minuscole e il salvataggio sostituisce il profilo esistente. Profili malformati presenti nelle vecchie impostazioni vengono ignorati, mentre espressioni regolari e opzioni non valide vengono rifiutate prima della persistenza.

Il limite è di 4.096 unità UTF-16, 64 termini semplici, 4 MiB di contenuto testuale esaminato per allegato e 8 MiB di testo nel documento XPath sintetico. XPath limita ogni valore a 1 MiB, lo storico a 256 revisioni e i campi personalizzati a 256 elementi; i bytes binari non vengono convertiti nel documento XPath. La ricerca comprende le voci correnti, storico e allegati quando richiesti, mentre XPath usa il proprio documento XML bounded e ignora la selezione dei campi. I bytes degli allegati, i valori della cronologia e i campi personalizzati vengono cancellati prima che la pagina dei risultati lasci la lettura autenticata. Il comportamento di riferimento è documentato nella [guida KeePass](https://keepass.info/help/base/search.html).
