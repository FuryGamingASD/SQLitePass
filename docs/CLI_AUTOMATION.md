# Automazione CLI

`SQLitePass.Cli` è un programma separato dalle UI Avalonia/WPF, dall’host browser e dai verificatori. Ogni avvio seleziona un file SQLitePass e crea una nuova sessione autenticata. Non legge la sessione desktop, i vault recenti o le preferenze di autorizzazione delle estensioni.

## Comandi disponibili

```text
SQLitePass.Cli.exe --help
SQLitePass.Cli.exe --version
SQLitePass.Cli.exe vault summary --file <percorso-vault> [--key-file <percorso-file-chiave>] [--credential-stdin] [--timeout-ms <1-120000>]
```

Su Linux il nome del programma è `SQLitePass.Cli`. `vault summary` autentica il vault e restituisce soltanto il conteggio aggregato delle voci attive, con lo stesso percorso Core autenticato usato dal contratto per estensioni. Non legge titoli, nomi utente, URL o password per costruire la risposta. Non modifica il vault. La verifica d’integrità rifiuta file non SQLitePass e formati che richiedono la migrazione interattiva dell’app desktop.

Ogni comando `vault` legge la policy amministrativa di sistema. Una policy presente ma non valida o non leggibile impedisce l’apertura prima di accedere al vault o chiedere la credenziale e restituisce `policy_restricted` con codice 10. `--help` e `--version` non aprono vault e restano disponibili senza autenticazione.

Esempio di risposta riuscita:

```json
{"schemaVersion":1,"activeEntryCount":42}
```

`--version` produce JSON con la versione semantica dell’assembly. `--help` stampa la sintassi senza aprire un vault.

## Autenticazione

Quando stdin è un terminale, il programma chiede la password su stderr e legge i tasti senza eco. `--key-file` seleziona facoltativamente un file chiave. È supportata anche l’autenticazione con il solo file chiave.

Per un processo automatizzato, passare `--credential-stdin` e fornire la password UTF-8 su stdin, terminata da newline o EOF. Il parametro abilita solo questo canale e non include la password. Il chiamante dovrebbe collegare al processo una pipe privata e scriverla direttamente dal proprio archivio di segreti. Non inserirla nella riga di comando, nell’ambiente, nella cronologia della shell o in un file temporaneo. Evitare comandi shell che espandono il valore del segreto.

Il canale redirected accetta fino a 4.096 caratteri e attende fino al primo tra il timeout di 30 secondi del canale e `--timeout-ms`. Il limite `--timeout-ms` controlla quindi anche l’attesa di input, oltre ad autenticazione e lettura del vault, da 1 a 120.000 millisecondi con default di 120 secondi. `Ctrl+C` interrompe l’operazione. Su Unix il processo registra esplicitamente `SIGINT`, anche quando stdin è una pipe e non è presente un terminale. Linux usa `poll` e Windows usa `PeekNamedPipe` con intervalli di 100 ms, così il timeout interrompe anche una pipe senza dati. Le credenziali non vengono scritte su stdout, stderr, log o file del vault. Buffer temporanei di byte e caratteri vengono azzerati dopo l’uso.

L’apertura di un vault già acquisito da una UI o da un altro processo SQLitePass viene rifiutata. Per i vault Format 1 che richiedono migrazione, il CLI esce con errore. La migrazione va avviata esplicitamente dall’app desktop. I file KeePass KDBX/XML vanno prima importati attraverso i confini d’importazione dell’applicazione.

## Codici di uscita

Gli errori sono oggetti JSON redatti su stderr con `schemaVersion`, `error` e `exitCode`. Nessun messaggio grezzo o stack trace viene esposto.

| Codice | Valore `error` | Significato |
| ---: | --- | --- |
| 0 | — | Operazione riuscita. Il risultato è su stdout |
| 2 | `usage_error` | Comando o opzioni non validi |
| 3 | `credential_input_required` | Canale assente/non valido, file chiave non disponibile o input fuori limite |
| 4 | `authentication_failed` | Credenziale del vault errata |
| 5 | `vault_unavailable` | File non disponibile, accesso negato, file sostituito o lease già acquisito |
| 6 | `vault_invalid` | Integrità, autenticazione crittografica o formato non supportati |
| 7 | `operation_timed_out` | Scaduto il limite dell’operazione |
| 8 | `operation_cancelled` | Operazione annullata dall’utente |
| 9 | `internal_error` | Errore interno redatto |
| 10 | `policy_restricted` | Policy amministrativa presente ma non valida o non leggibile |

## Pubblicazione separata

Il CI pubblica il CLI come pacchetto self-contained separato per ciascun sistema operativo e ne avvia `--version`. Il CLI non viene aggiunto agli installer desktop.

```powershell
dotnet publish SQLitePass.Cli/SQLitePass.Cli.csproj -c Release -r win-x64 --self-contained true -o artifacts/cli/win-x64
dotnet publish SQLitePass.Cli/SQLitePass.Cli.csproj -c Release -r linux-x64 --self-contained true -o artifacts/cli/linux-x64
```

I pacchetti CI sono evidenza di verifica. La pubblicazione su store o release è separata e non è dichiarata da questa guida.

## Verifica

`CliProcessTests` contiene 15 casi, incluso l’apphost realmente compilato sui runner Windows e Linux. Verifica help/versione, JSON, autenticazione ripetuta, password e file chiave, file chiave senza password, argomenti con segreti rifiutati, pipe chiuse, file occupato, database invalido, stati di policy assente/valida/non valida, timeout con stdin inattivo, annullamento SIGINT in Linux senza terminale e redazione dei marker sintetici nei risultati e nei temporanei. `MasterKeySpanTests` controlla che l’input in buffer derivi la stessa chiave del percorso stringa e possa essere cancellato. `Invoke-Ci.ps1` pubblica inoltre il pacchetto self-contained della piattaforma e ne verifica la versione.

La Fase 5.3 non cambia SQLite Format 2, i payload cifrati, KDBX/XML o l’autorizzazione per richiesta delle estensioni. La CLI richiede un’autenticazione locale nuova e non usa l’autorità di una finestra aperta.

La [verifica indipendente su `f3b4c37`](audit/KEEPASS_PHASE_5_REVIEW.md) ha controllato una policy malformata nel processo figlio, la scadenza a pipe vuota sia con apphost sia con pacchetto autonomo Windows e il limite più breve su una riga incompleta.

## Verifica multipiattaforma della Fase 6.1

Il run [Verify 52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) ha passato `CliProcessTests.TimeoutCoversAnIdleRedirectedCredentialPipe` su Windows x64 e Linux x64. La pipe resta aperta senza inviare una credenziale, il termine configurato scade e il processo termina entro il limite. Entrambi i job hanno pubblicato il CLI self-contained e verificato `--version`. Questa prova automatica non cambia il comportamento di autenticazione e non contiene credenziali reali. Il [rapporto della matrice](audit/KEEPASS_PHASE_6_PLATFORM_MATRIX.md) distingue i controlli release-only saltati.
