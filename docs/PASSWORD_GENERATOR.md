# Generatore di password

Il generatore crea password con `RandomNumberGenerator` e verifica che la lunghezza consenta di includere ogni classe selezionata. Le opzioni disponibili comprendono maiuscole, minuscole, cifre, simboli, parentesi, esclusione dei caratteri ambigui e un insieme personalizzato.

## Profili

Il dialogo consente di salvare, caricare e rimuovere profili nominati. Un profilo conserva la lunghezza, le classi abilitate, l'opzione per escludere caratteri ambigui e l'insieme personalizzato. I nomi sono univoci senza distinzione tra maiuscole e minuscole.

I profili sono preferenze dell'applicazione nel file locale `appsettings.json`. Non contengono password generate, segreti del vault o dati delle voci. Il limite è di 50 profili, con lunghezze da 6 a 64, nomi fino a 64 caratteri e insiemi personalizzati fino a 256 unità UTF-16. Le impostazioni precedenti, prive della proprietà dei profili, continuano a essere lette senza migrazione del vault.

I caratteri personalizzati si aggiungono alle classi selezionate. Il generatore rimuove i duplicati dal pool e applica anche a questo insieme l'esclusione dei caratteri ambigui. Il dialogo rigenera il risultato quando si cambia un'opzione.

## Distribuzione casuale

Il generatore tratta ogni elemento Unicode come un valore scalare e usa `RandomNumberGenerator`. Quando sono attive più classi, richiede almeno un carattere per ciascun insieme. Un carattere che appartiene a più insiemi può soddisfare più requisiti.

Per le lunghezze selezionabili nell'interfaccia, da 6 a 64, il generatore conta con `BigInteger` le continuazioni valide per ogni stato e sceglie ogni carattere con probabilità proporzionale al numero di completamenti che lascia. In questo modo ogni stringa valida della lunghezza richiesta ha la stessa probabilità, anche quando gli insiemi si sovrappongono. Per le lunghezze Core da 65 a 1024, estrae stringhe uniformi dal pool e rifiuta quelle che non soddisfano tutti gli insiemi. Il rifiuto condizionato conserva la distribuzione uniforme tra i risultati validi.

I test verificano conteggi combinatori di insiemi sovrapposti, presenza di ogni classe, Unicode supplementare e lunghezza massima. Questi controlli verificano la logica della distribuzione, mentre la qualità del generatore crittografico resta affidata alle primitive .NET e al sistema operativo.

## Limiti rispetto a KeePass

La documentazione KeePass descrive anche profili, pattern con regole e passphrase nel [generatore KeePass](https://keepass.info/help/base/pwgenerator.html). SQLitePass implementa profili, insiemi personalizzati e campionamento uniforme condizionato alle classi selezionate. Pattern avanzati, regole configurabili indipendenti dai gruppi di caratteri e passphrase restano da realizzare.

La barra di qualità è un indicatore euristico e non una misura dell'entropia effettiva di una password scelta dall'utente.
