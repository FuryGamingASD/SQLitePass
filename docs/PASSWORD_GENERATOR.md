# Generatore di password

Il generatore crea password con `RandomNumberGenerator` e verifica che la lunghezza consenta di includere ogni classe selezionata. Le opzioni disponibili comprendono maiuscole, minuscole, cifre, simboli, parentesi, esclusione dei caratteri ambigui e un insieme personalizzato.

## Profili

Il dialogo consente di salvare, caricare e rimuovere profili nominati. Un profilo conserva la lunghezza, le classi abilitate, l'opzione per escludere caratteri ambigui e l'insieme personalizzato. I nomi sono univoci senza distinzione tra maiuscole e minuscole.

I profili sono preferenze dell'applicazione nel file locale `appsettings.json`. Non contengono password generate, segreti del vault o dati delle voci. Il limite è di 50 profili, con nomi fino a 64 caratteri e insiemi personalizzati fino a 256 unità UTF-16. Le impostazioni precedenti, prive della proprietà dei profili, continuano a essere lette senza migrazione del vault.

I caratteri personalizzati si aggiungono alle classi selezionate. Il generatore rimuove i duplicati dal pool e applica anche a questo insieme l'esclusione dei caratteri ambigui. Il dialogo rigenera il risultato quando si cambia un'opzione.

## Limiti rispetto a KeePass

La documentazione KeePass descrive anche profili, pattern con regole e passphrase nel [generatore KeePass](https://keepass.info/help/base/pwgenerator.html). SQLitePass implementa i profili e gli insiemi di caratteri personalizzati in questo incremento. Pattern avanzati, regole obbligatorie configurabili e passphrase restano da realizzare. La distribuzione del generatore attuale non è stata dimostrata uniforme sotto tutti i vincoli di classe, quindi non va interpretata come una garanzia statistica di campionamento uniforme.

La barra di qualità è un indicatore euristico e non una misura dell'entropia effettiva di una password scelta dall'utente.
