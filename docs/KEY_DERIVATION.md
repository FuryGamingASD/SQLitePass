# Derivazione della chiave del vault

SQLitePass usa Argon2id e memorizza i parametri di derivazione nei metadata del vault. KeePass espone la configurazione della trasformazione della chiave nelle impostazioni di sicurezza del database e include uno strumento per stimare il numero di trasformazioni per un tempo di attesa scelto. [Impostazioni database KeePass](https://keepass.info/help/v2/dbsettings.html)

## Configurazione durante la creazione

Le finestre di creazione dei vault WPF e Avalonia consentono di scegliere iterazioni, memoria, parallelismo e tempo obiettivo. L’intervallo accettato è da 1 a 20 iterazioni, da 8 a 512 MiB di memoria e da 1 a 16 lane. La memoria deve essere almeno otto KiB per lane. Il tempo obiettivo è compreso tra 100 ms e 10 secondi e preimpostato a un secondo.

La calibrazione esegue una derivazione Argon2id con un’iterazione e stima il numero di iterazioni in base al tempo misurato sul dispositivo. La stima viene limitata al massimo supportato di 20 iterazioni. Se il limite impedisce di raggiungere il tempo obiettivo, la finestra lo segnala e mostra comunque la stima. Il risultato dipende dal carico e dall’hardware e non è una garanzia sul tempo di sblocco successivo. I campi restano modificabili dopo la calibrazione.

La configurazione scelta si applica ai nuovi vault SQLitePass e ai nuovi vault creati durante l’import KDBX in Avalonia. L’algoritmo resta Argon2id. L’import KDBX continua ad applicare i propri limiti ai parametri del file sorgente e usa i parametri selezionati per proteggere il vault di destinazione.

## Compatibilità e limiti

La modifica scrive i campi KDF già presenti nei metadata e non introduce migrazioni. I vault esistenti continuano ad aprirsi con i propri parametri. La modifica dei parametri di un vault esistente richiede ancora una funzione di riconfigurazione con rekey, che non è inclusa in questo incremento. Non sono ancora configurabili altri KDF offerti da KeePass.
