# API locale per client esterni

## Ambito e disponibilità

La versione 1 è un contratto locale read-only per client eseguibili separati. In questa versione il flusso UI è disponibile nella finestra Avalonia con vault aperto su Windows e Linux. Non è integrato nel client WPF e non carica assembly, script o plugin KeePass nella UI o nel Core. Il client di esempio è una dimostrazione riproducibile, non un adapter per plugin di terzi.

Ogni avvio richiede la selezione del file e la conferma della sua identità. SQLitePass mostra il nome e l’hash SHA-256 completo. La conferma autorizza quel pacchetto soltanto per l’esecuzione corrente. Per ogni richiesta il client, l’operazione e il vault sono mostrati di nuovo e richiedono un consenso separato. La registrazione non viene salvata fra le sessioni. L’hash identifica i byte del file selezionato, ma non autentica l’autore o il publisher. Verificare la provenienza del client prima di confermarlo.

Il client non riceve percorsi del vault, handle SQLite, chiavi o oggetti dominio. Può ottenere solo la risposta definita dall’operazione autorizzata. La prima operazione che legge il vault restituisce un conteggio aggregato delle voci attive, senza record o valori. I discendenti del Cestino e il gruppo Modelli sono esclusi. La lettura avviene attraverso la transazione autenticata Core. Le scritture, l’accesso diretto al database, le credenziali, gli OTP e l’interpolazione di segreti non fanno parte di v1.

## Trasporto e schema v1

Il client è avviato dall’applicazione. Il trasporto usa stdin e stdout del solo processo avviato, senza listener o endpoint di rete. Ogni messaggio è un frame composto da un intero unsigned a 32 bit little-endian con la lunghezza del corpo, seguito da JSON UTF-8. Il corpo deve essere fra 1 e 65.536 byte. Campi mancanti, duplicati o sconosciuti, JSON non valido e frame troncati o fuori limite sono rifiutati. La profondità JSON massima è 8.

Richiesta di conteggio:

```json
{"version":1,"type":"request","requestId":"a1b2c3","operation":"vault.count-active-entries"}
```

`requestId` è opaco, univoco per client e lungo al massimo 128 caratteri. `operation` è una stringa bounded. Le sole operazioni v1 sono `protocol.info` e `vault.count-active-entries`.

Risposta autorizzata di conteggio:

```json
{"version":1,"type":"result","requestId":"a1b2c3","code":"Authorized","activeEntryCount":12,"negotiatedProtocolVersion":null}
```

Risposta a `protocol.info`:

```json
{"version":1,"type":"result","requestId":"a1b2c3","code":"Authorized","activeEntryCount":null,"negotiatedProtocolVersion":1}
```

Dopo la risposta il client invia un acknowledgement con la stessa richiesta e il risultato:

```json
{"version":1,"type":"ack","requestId":"a1b2c3","code":"Authorized","activeEntryCount":12}
```

Le risposte negate non possono includere un conteggio o una versione negoziata. I codici stabili sono `Authorized`, `ConsentRequired`, `ClientNotInstalled`, `NotConsented`, `UnsupportedProtocol`, `OperationNotAllowed`, `InvalidRequest`, `RequestReplayed`, `RequestExpired`, `CapacityExceeded`, `VaultChanged` e `Revoked`. Gli identificativi di richiesta sono consumati anche se l’utente nega il consenso. Il broker limita a 256 le richieste vive per client e usa una scadenza di 30 secondi. Dopo l’acknowledgement l’host impone un limite effettivo di 5 secondi. Su Windows l’attesa del processo controlla il token a intervalli di 100 ms; alla scadenza il dispose chiude il Job Object con kill-on-close, gli handle e la directory staged. Il limite vale per risposte autorizzate e negate.

L’evoluzione deve assegnare una nuova versione prima di ampliare i campi o i permessi. Un client v1 rifiuta versioni sconosciute. Campi o operazioni nuove non ereditano il consenso alle operazioni esistenti. Il broker mantiene un deny-by-default e verifica un’identità SHA-256 osservata dal launcher, identità della sessione e del provider, consenso, scadenza, replay e generazione di revoca prima di restituire un risultato.

## Isolamento dei processi

| Sistema | Restrizioni del launcher | Evidenza automatica |
| --- | --- | --- |
| Windows | AppContainer senza capabilities di rete, stdin/stdout e stderr esplicitamente selezionati, client staged read/execute, ambiente ridotto, directory temporanea isolata e Job Object con un solo processo e kill-on-close. | Verifier Windows locale e in CI. Il probe non legge un file marker del vault, una variabile marker dell’host o il processo padre e non raggiunge un listener loopback. |
| Linux | Bubblewrap con namespace user, mount, PID, rete, IPC e UTS privati, runtime e client read-only, tmpfs `/tmp` limitata a 16 MiB, ambiente ridotto e nessun mount di home o vault. | Verifier Linux nel run CI [52541656874](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52541656874). Su Ubuntu 24.04 CI installa il profilo `bwrap-userns-restrict` distribuito da AppArmor e lo carica per Bubblewrap, lasciando attiva la restrizione user-namespace globale. Il probe non legge il file marker del vault o la variabile dell’host, non raggiunge loopback e non vede il PID host. La namespace PID isola i processi host, ma non impedisce al client di creare un figlio al suo interno. |

Se AppContainer, Bubblewrap o le policy di namespace non sono disponibili, SQLitePass rifiuta l’avvio. Non esiste fallback senza sandbox. Su Ubuntu con restrizioni AppArmor per gli user namespace, l’amministratore deve abilitare il profilo Bubblewrap fornito dal sistema. Il CI usa il profilo del pacchetto senza modificare il sysctl globale. I limiti per sistema operativo e i confini di fiducia sono descritti nel [modello di minaccia](THREAT_MODEL.md#phase-5-extension-api). Queste restrizioni non proteggono da kernel o amministratore compromessi, né da un altro processo con gli stessi diritti utente in grado di ispezionare o modificare dati applicativi per utente.

## Client di esempio e verifiche

Il client invia `vault.count-active-entries`, legge un solo risultato, verifica `requestId`, invia l’acknowledgement e termina. Per pubblicare un eseguibile self-contained dalla radice del repository:

```powershell
dotnet publish SQLitePass.Extension.SampleClient/SQLitePass.Extension.SampleClient.csproj -c Release -r win-x64 --self-contained true -o artifacts/extension/win-x64
dotnet publish SQLitePass.Extension.SampleClient/SQLitePass.Extension.SampleClient.csproj -c Release -r linux-x64 --self-contained true -o artifacts/extension/linux-x64
```

L’applicazione deve essere avviata dal menu **Avvia un client esterno…** della finestra Avalonia con il vault già aperto. Non avviare il sample direttamente per leggere il vault. La verifica di sandbox e protocollo viene eseguita da `SQLitePass.Extension.Verification` sul binario pubblicato e usa esclusivamente dati sintetici. Verifica diniego, isolamento, modifica del pacchetto dopo consenso, crash, cleanup e risposta autorizzata/non autorizzata. Il caso `--timeouts` fa attendere il client 9 secondi dopo un ACK valido mentre l’host ha un termine di 5 secondi, per entrambe le classi di risposta, e controlla la rimozione dello staging dopo la cancellazione.

La suite Core contiene regressioni per deny-by-default, consenso e revoca, protocollo, replay, scadenza, vault errato e copie con identità di record e revisioni corrispondenti. L’integrazione Linux deve essere osservata nella job Linux del workflow. Il test locale Windows non viene presentato come prova Linux. Le verifiche non costituiscono audit con plugin KeePass binari, browser installati o sorgenti client non fidati.

La [verifica indipendente su `f3b4c37`](audit/KEEPASS_PHASE_5_REVIEW.md) ha misurato la scadenza Windows dopo ACK. Con uscita ritardata di 9 secondi, l’attesa si è interrotta a circa 5 secondi sia per `Authorized` sia per `ClientNotInstalled`. La directory temporanea è stata rimossa in entrambi i casi.

La Fase 6.1 ripete lo stesso caso nel job Linux oltre al job Windows. In [Verify 52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533), entrambi i sistemi hanno superato la risposta autorizzata, il diniego, il timeout post-ACK e la pulizia dello staging. Il caso usa un client sintetico che ritarda l’uscita per nove secondi mentre l’host applica il limite di cinque secondi. I dettagli di ambiente e i limiti sono nella [matrice piattaforme](audit/KEEPASS_PHASE_6_PLATFORM_MATRIX.md).

## Compatibilità

Il contratto non modifica SQLite Format 2, lo schema o `user_version=2`. I vault esistenti non richiedono migrazione. Il broker Core di credenziali browser #254 resta distinto dal riempimento diretto #258. Non viene promessa compatibilità binaria con plugin KeePass.
