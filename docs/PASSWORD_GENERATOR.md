# Generatore di password

Entrambe le interfacce consentono di salvare e rimuovere profili nominati, selezionarne uno e scegliere se applicarlo automaticamente alle nuove voci standard. WPF e Avalonia offrono anteprime multiple, selezione del risultato, stima individuale e qualità media usando il servizio di anteprima condiviso nel Core. Entrambe invalidano e annullano il calcolo obsoleto quando cambiano le opzioni. Quando il dialogo viene aperto dall’editor, il selettore può offrire anche un profilo temporaneo derivato dalla password corrente. Le preferenze restano locali.

Il generatore usa `RandomNumberGenerator` e offre due modalità. La modalità a classi campiona dall'unione deduplicata dei caratteri selezionati. Un'opzione consente di richiedere almeno un carattere da ogni classe selezionata. È attiva per impostazione iniziale per mantenere il comportamento delle versioni precedenti, mentre KeePass usa il set deduplicato come pool e può esprimere regole obbligatorie tramite i pattern. Le opzioni includono maiuscole, minuscole, cifre, il set di caratteri speciali KeePass, parentesi, trattino, trattino basso, spazio, Latin-1, esclusione dei caratteri ambigui e caratteri personalizzati. Il set di simboli comuni di SQLitePass è mantenuto separatamente per preservare i profili esistenti.

## Profili

Il dialogo consente di salvare, caricare e rimuovere profili nominati. Un profilo conserva la lunghezza, le classi abilitate, l'esclusione dei caratteri ambigui, il requisito di ogni classe, il vincolo che ogni carattere compaia al massimo una volta, gli insiemi personalizzati ed esclusi, la modalità pattern, la permutazione e l'eventuale uso automatico per le nuove voci. Si può selezionare un solo profilo automatico. I nomi sono univoci senza distinzione tra maiuscole e minuscole.

I profili sono preferenze dell'applicazione nel file locale `appsettings.json`. Non contengono password generate, segreti del vault o dati delle voci. Il limite è di 50 profili, con lunghezze da 6 a 64, nomi fino a 64 caratteri e insiemi personalizzati fino a 256 unità UTF-16. Le impostazioni precedenti, prive della proprietà dei profili, continuano a essere lette senza migrazione del vault. I profili con la vecchia opzione dei simboli conservano quel set e non abilitano automaticamente il set speciale KeePass.

I caratteri personalizzati si aggiungono alle classi selezionate. Il generatore rimuove i duplicati dal pool e applica anche a questo insieme l'esclusione dei caratteri ambigui. Il dialogo rigenera il risultato quando si cambia un'opzione.

## Anteprima e qualità stimata

Il servizio condiviso nel Core genera in background al massimo 50 valori e si interrompe dopo 1,5 secondi quando sono disponibili almeno due risultati. L'elenco consente di selezionare il valore aggiornato dalle azioni di copia o uso nella voce. Il dialogo mostra la stima del risultato selezionato e la media dei risultati visibili. Le modifiche alle opzioni o la chiusura annullano il calcolo e rimuovono subito l'anteprima obsoleta. Le password restano nello stato in memoria della finestra e i controlli vengono svuotati alla chiusura. Le stringhe .NET sono immutabili, quindi la cancellazione dei riferimenti non garantisce la sovrascrittura dei byte già allocati.

Il valore mostrato è la forza stimata in bit secondo l'algoritmo KeePass 2.62. Il valutatore cerca combinazioni di pattern che coprono l'intera password, confrontando i costi per i caratteri singoli con quelli di password popolari, ripetizioni, sequenze numeriche e sequenze a differenza costante. Riconosce varianti di maiuscole/minuscole e sostituzioni leet per le corrispondenze con la lista popolare. Il costo minimo della copertura determina la stima. La ricerca tra le combinazioni è limitata a 500 ms. L'algoritmo segue la [documentazione KeePass sulla stima qualità](https://keepass.info/help/kb/pw_quality_est.html) e i vettori pubblicati nella stessa pagina sono coperti dai test. La lista è locale, non viene inviata in rete ed è attribuita a Mark Burnett nei [terzi componenti](THIRD_PARTY_NOTICES.md). Il numero è una stima, non una misura garantita del costo di attacco. Per contenere il lavoro durante la modifica dei campi, SQLitePass non calcola la stima oltre 1.024 unità UTF-16; questo coincide con la lunghezza massima generabile dal Core. I candidati più lunghi restano generabili ma non mostrano stima individuale né media. La barra visiva si ferma a 128 bit mentre l'etichetta conserva il valore intero. Il generatore non filtra né ordina i candidati per stima. KeePass [sconsiglia di scegliere una password in base al punteggio più alto](https://keepass.info/help/kb/faq.html), perché la scelta condizionata cambia il criterio di selezione.

Il metodo Core storico `PasswordGenerator.CalculateEntropy` resta disponibile per compatibilità del codice e conserva la vecchia scala euristica 0–100. Le interfacce e il nuovo flusso usano `PasswordGenerator.EstimateQualityBits`.

Il codice della finestra KeePass [limita l'elenco a 50 valori](https://github.com/Lakerfield/keepass/blob/main/KeePass/Forms/PwGeneratorForm.cs#L1672) e interrompe la generazione dopo circa 1,5 secondi, dopo almeno due risultati. SQLitePass adotta lo stesso numero massimo visualizzato e lo stesso limite temporale. L'interfaccia resta non bloccata e scarta anteprime obsolete quando le impostazioni cambiano. La quantità non è regolabile, come nel flusso KeePass.

## Profilo derivato dalla password precedente

Quando il generatore viene aperto dall'editor di una voce con una password non vuota, WPF e Avalonia offrono `Deriva dalla password precedente` e la selezionano inizialmente. È una scelta temporanea che non viene salvata nei profili senza un'azione esplicita di salvataggio. La funzione segue la classificazione KeePass: una lettera o cifra abilita tutto il relativo insieme, un simbolo riconosciuto abilita il set KeePass, e parentesi, Latin-1, spazio, trattino e trattino basso abilitano i rispettivi insiemi. I caratteri non classificati restano letterali. Il pool è l'unione deduplicata e non forza una presenza da ogni sottoinsieme, come nel comportamento KeePass documentato.

La lunghezza derivata è il numero di valori scalari Unicode della password precedente. Per caratteri BMP coincide con il conteggio KeePass. Per caratteri supplementari SQLitePass conserva un carattere per valore scalare, mentre KeePass 2.x calcola la lunghezza in unità UTF-16. La derivazione non crea un profilo persistente e non salva il contenuto della password precedente. Se l'utente salva esplicitamente le opzioni come profilo nominato, il salvataggio riesce entro i normali limiti dei profili, con lunghezze da 6 a 64 e insiemi personalizzati fino a 256 unità UTF-16. L'editor applica la password generata solo dopo l'accettazione del dialogo e salva nel vault solo insieme al salvataggio esplicito della voce.

## Caratteri da escludere

Il generatore accetta fino a 256 unità UTF-16 di caratteri esplicitamente vietati. Li rimuove dai set di classe e dai set personalizzati. In modalità pattern li rimuove dalle opzioni dei placeholder e rifiuta un carattere letterale vietato. Se l'esclusione svuota una classe richiesta, il generatore non produce una password. La lista è salvata nel profilo e resta nelle preferenze locali.

L'impostazione automatica è facoltativa. Quando è attiva, l'apertura dell'editor di una nuova voce genera la password con quel profilo e la inserisce nel campo password. La password resta nel draft della voce e viene salvata nel vault solo insieme al salvataggio esplicito della voce. Le modifiche successive al profilo si applicano alle nuove voci. L'impostazione vive in `appsettings.json` e non cambia i vault esistenti.

## Caratteri univoci

Si può richiedere che ogni carattere Unicode generato compaia al massimo una volta. In modalità a classi, il generatore estrae una permutazione uniforme dei caratteri distinti che soddisfa anche le classi obbligatorie. Se la lunghezza supera il pool distinto, o non esiste una combinazione che copra le classi selezionate, la generazione viene rifiutata. In modalità pattern, ogni scelta successiva esclude i caratteri già utilizzati, inclusi quelli letterali. Se una posizione non ha più caratteri disponibili, la generazione viene rifiutata. L'opzione è salvata nel profilo e si applica anche alla generazione automatica delle nuove voci.

L'opzione funziona anche con pattern, in accordo con KeePass. Un pattern che richiede letterali ripetuti, come due trattini letterali, non è compatibile con il vincolo e viene rifiutato. Un placeholder ripetuto resta valido se a ogni posizione è disponibile almeno un carattere mai usato.

## Distribuzione casuale

Il generatore tratta ogni elemento Unicode come un valore scalare e usa `RandomNumberGenerator`. Quando sono attive più classi, richiede almeno un carattere per ciascun insieme. Un carattere che appartiene a più insiemi può soddisfare più requisiti.

Quando il requisito di ogni classe è attivo, per la generazione con ripetizioni ammesse alle lunghezze selezionabili nell'interfaccia da 6 a 64, il generatore conta con `BigInteger` le continuazioni valide per ogni stato e sceglie ogni carattere con probabilità proporzionale al numero di completamenti che lascia. In questo modo ogni stringa valida della lunghezza richiesta ha la stessa probabilità, anche quando gli insiemi si sovrappongono. Per le lunghezze Core da 65 a 1024, estrae stringhe uniformi dal pool e rifiuta quelle che non soddisfano tutti gli insiemi. Il rifiuto condizionato conserva la distribuzione uniforme tra i risultati validi. Profili senza classi obbligatorie, compreso quello derivato, campionano direttamente dal pool deduplicato.

Con il vincolo di caratteri univoci in modalità a classi, i conteggi esatti usano permutazioni senza ripetizioni e inclusione-esclusione per calcolare quante continuazioni coprono le classi mancanti. La selezione pesata per completamenti dà la stessa probabilità a ogni stringa distinta valida. In questa modalità la lunghezza è limitata al numero di caratteri distinti nel pool. Nei pattern, ogni posizione seleziona uniformemente tra i caratteri previsti dal placeholder rimasti disponibili, riproducendo la regola di KeePass. Il campionamento uniforme e i conteggi a classi includono caratteri Unicode supplementari come valori scalari.

I test verificano conteggi combinatori di insiemi sovrapposti, confronto con enumerazione esaustiva delle permutazioni, unicità, presenza di ogni classe, Unicode supplementare e rifiuto di lunghezze impossibili. Questi controlli verificano la logica della distribuzione, mentre la qualità del generatore crittografico resta affidata alle primitive .NET e al sistema operativo.

## Pattern KeePass

La modalità pattern supporta i placeholder documentati da KeePass 2.x `a`, `A`, `U`, `d`, `h`, `H`, `l`, `L`, `u`, `v`, `V`, `Z`, `c`, `C`, `z`, `p`, `b`, `s`, `S` e `x`. Supporta caratteri letterali con `\`, ripetizione del placeholder precedente con `{n}` e set personalizzati `[...]`. Nei set personalizzati `^` rimuove l'elemento che segue dal set accumulato. I duplicati nel set vengono rimossi. La permutazione casuale finale è facoltativa e permette di usare i pattern per requisiti di composizione senza mantenere l'ordine dei blocchi.

Esempi

- `d{4}` produce quattro cifre.
- `\H\e\x\:\ H{4}` produce `Hex: ` seguito da quattro cifre esadecimali maiuscole.
- `[d\m\@^\3]{5}` produce cinque caratteri scelti tra le cifre, `m` e `@`, escludendo `3`.

La lunghezza del risultato pattern è determinata dai placeholder e dalle ripetizioni, con un limite di 1024 caratteri Unicode. Il valore della lunghezza e gli insiemi della modalità a classi restano salvati nel profilo e sono ignorati durante la generazione del pattern. I caratteri Unicode supplementari sono gestiti come valori scalari, con una rappresentazione più ampia di quella indicata nella guida KeePass.

## Limiti rispetto a KeePass

Il [generatore integrato di KeePass](https://keepass.info/help/base/pwgenerator.html) documenta profili, pattern e opzioni avanzate. Le passphrase sono offerte da [plugin KeePass separati](https://keepass.info/plugins.html) e non fanno parte del perimetro delle 48 funzionalità integrate qui confrontate. SQLitePass implementa profili, set deduplicati, campionamento uniforme a classi, pattern, generazione facoltativa per nuove voci, caratteri esclusi, unicità con classi e pattern, range dedicati, derivazione dalla password precedente, anteprima temporizzata fino a 50 valori e valutazione in bit compatibile con KeePass. Il flusso di anteprima mantiene la media e non seleziona il candidato in base al punteggio.

La stima resta informativa e non misura la sicurezza effettiva di una password scelta dall'utente. Il sorgente adattato e la lista separata delle password popolari sono documentati in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Il limite sulle password oltre 1.024 unità UTF-16 segue il limite massimo del generatore Core e non lascia non stimate password che SQLitePass può generare.
