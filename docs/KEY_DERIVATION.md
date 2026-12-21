# Derivazione della chiave del vault

SQLitePass usa Argon2id e memorizza i parametri di derivazione nei metadata del vault. KeePass espone la configurazione della trasformazione della chiave nelle impostazioni di sicurezza del database e include uno strumento per stimare il numero di trasformazioni per un tempo di attesa scelto. [Impostazioni database KeePass](https://keepass.info/help/v2/dbsettings.html)

## Configurazione durante la creazione

Le finestre di creazione dei vault WPF e Avalonia consentono di scegliere iterazioni, memoria, parallelismo e tempo obiettivo. L’intervallo accettato è da 1 a 20 iterazioni, da 8 a 512 MiB di memoria e da 1 a 16 lane. La memoria deve essere almeno otto KiB per lane. Il tempo obiettivo è compreso tra 100 ms e 10 secondi e preimpostato a un secondo.

La calibrazione esegue una derivazione Argon2id con un’iterazione e stima il numero di iterazioni in base al tempo misurato sul dispositivo. La stima viene limitata al massimo supportato di 20 iterazioni. Se il limite impedisce di raggiungere il tempo obiettivo, la finestra lo segnala e mostra comunque la stima. Il risultato dipende dal carico e dall’hardware e non è una garanzia sul tempo di sblocco successivo. I campi restano modificabili dopo la calibrazione.

La configurazione scelta si applica ai nuovi vault SQLitePass e ai nuovi vault creati durante l’import KDBX in Avalonia. L’algoritmo resta Argon2id. L’import KDBX continua ad applicare i propri limiti ai parametri del file sorgente e usa i parametri selezionati per proteggere il vault di destinazione.

## Riconfigurazione di un vault esistente

La rotazione delle credenziali consente anche di cambiare iterazioni, memoria e parallelismo Argon2id nei vault già aperti. Il dialogo parte dai parametri correnti e offre la calibrazione locale usando il fattore di sostituzione. Se i parametri non vengono modificati, la rotazione mantiene quelli esistenti.

La nuova chiave viene derivata con un sale casuale e i parametri selezionati. Lo storage usa il rekey transazionale esistente per cifrare di nuovo gruppi, voci e il nome utente predefinito protetto, aggiornando i metadata autenticati nella stessa operazione. Prima della modifica viene creata una copia di recupero con la credenziale e il KDF precedenti. Una cancellazione o un errore non pubblica una rotazione parziale. Il file e lo schema del vault restano invariati.

La copia preventiva e gli altri backup precedenti alla rotazione continuano a richiedere le vecchie credenziali e usano i parametri KDF registrati nella copia. Conservare tali credenziali finché quei backup possono servire al recupero.

## Compatibilità e limiti

I parametri scelti si applicano ai nuovi vault e alla rotazione delle credenziali dei vault esistenti, senza migrazioni. Argon2id resta l’unico KDF configurabile. Altri KDF offerti da KeePass e verifiche con ulteriori versioni e impostazioni restano aperti.
