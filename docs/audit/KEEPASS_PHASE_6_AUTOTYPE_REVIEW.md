# Revisione Auto-Type Windows · Fase 6.5

## Verifica su `6c5d31e` · 31 dicembre 2026

[Verify 52931038232](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52931038232) è stato avviato su main con `release_rehearsal=false`. Il job Windows ha completato la prova nativa a due canali, il fallback e la sostituzione esterna della clipboard. Il verifier aggiornato controlla focus, identità della finestra, due trasferimenti, testo al destinatario e ripristino del testo precedente. Anche il [run post-merge #294](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52882297772) era riuscito. L’esito attuale lascia aperta l’attribuzione retrospettiva del singolo errore di #289.

## Evento osservato

Il primo tentativo del workflow [Verify PR #289, run 52844506965](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52844506965), sul commit `8a40b63714e9ed19427e49b831178d9ead509a94`, ha superato i probe di clipboard, tasti speciali e modificatori. È poi fallito in `VerifyWindowsRestoreAsync` con “Two-channel Auto-Type did not send the expected synthetic fields to the native target.” Il controllo interrompeva il caso prima dell’asserzione di ripristino clipboard. Il tentativo successivo dello stesso workflow è passato. Quel rerun da solo non identifica né elimina una race.

## Analisi della sincronizzazione

Il target sintetico crea una finestra Avalonia e, nell’evento `Opened`, accoda `Activate()` e `username.Focus()` alla priorità `Background`. Il verificatore precedente considerava pronta la finestra non appena titolo, PID e foreground HWND corrispondevano. Non aspettava che Avalonia avesse assegnato il focus al campo username. Questi controlli stabilivano l’identità della finestra, ma non la disponibilità del destinatario dei due paste.

Il log del primo fallimento non contiene i contatori del trasferimento, lo stato del focus o i dettagli HWND. La race del peer è quindi una causa tecnica concreta e coerente con il codice, ma il vecchio run non permette di attribuire retroattivamente l’errore con certezza. Non è emersa evidenza di una regressione nella sessione clipboard di produzione. Il controllo finale di ripristino non era ancora stato raggiunto nel tentativo fallito.

## Correzione del verifier

`NativeAutoTypeVerification` pubblica un marker `.ready` atomico solo dopo gli eventi di attivazione/focus e la verifica sul thread UI di `target.IsActive` e `username.IsFocused`. Il processo padre elimina marker obsoleti e aspetta insieme foreground HWND, PID, titolo e marker prima di inviare input. La lettura della clipboard precedente viene eseguita prima dell’avvio del peer per ridurre l’interferenza dei processi di probe con il focus.

`VerifyWindowsRestoreAsync` controlla due impostazioni di testo, due paste, due pulizie temporanee, i due campi sintetici ricevuti e il ripristino esatto del precedente testo clipboard. Gli errori riportano handle, PID, titolo, marker e conteggi senza includere i contenuti. La logica di produzione, le verifiche di destinazione, il lease temporaneo, la pulizia e il fallback non sono stati modificati.

## Evidenze e limiti

La correzione del verifier è integrata nella PR #292 al commit `0b7feb5de12acf8ab9f5e942cb71ecddf77c85b3`. I job Windows isolati del workflow PR hanno osservato la nuova readiness e il workflow post-merge su `main` [52867599568](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52867599568) è passato su Windows, Linux e Assemble. La CI osserva la finestra attiva e il focus effettivo, i due set/paste/clear, la ricezione dei campi sintetici e il ripristino esatto del testo clipboard precedente. La logica di produzione non cambia.

Il report del primo fallimento #289 non conservava i contatori né lo stato del focus. La race del peer è coerente con il codice e la readiness aggiornata è stata osservata nei job successivi, ma non attribuisce retroattivamente con certezza il singolo errore storico. Non è emersa evidenza di un difetto nel lease di produzione. `Build-AvaloniaCandidate.ps1 -VerifyDesktopIntegrations` continua a richiedere `RUNNER_ENVIRONMENT=github-hosted`; il probe locale si arresta sul guard prima di avviare un candidato o modificare la clipboard.

Restano separati la GUI KeePass, i receiver esterni, la cattura reale, Wayland nativo e la revisione indipendente. La suite locale completa Debug e Release del candidato successivo passa 1.154/1.154, ma non sostituisce la prova desktop isolata descritta sopra.
