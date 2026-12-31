# Revisione Auto-Type Windows · Fase 6.5

## Evento osservato

Il primo tentativo del workflow [Verify PR #289, run 52844506965](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52844506965), sul commit `8a40b63714e9ed19427e49b831178d9ead509a94`, ha superato i probe di clipboard, tasti speciali e modificatori. È poi fallito in `VerifyWindowsRestoreAsync` con “Two-channel Auto-Type did not send the expected synthetic fields to the native target.” Il controllo interrompeva il caso prima dell’asserzione di ripristino clipboard. Il tentativo successivo dello stesso workflow è passato. Quel rerun da solo non identifica né elimina una race.

## Analisi della sincronizzazione

Il target sintetico crea una finestra Avalonia e, nell’evento `Opened`, accoda `Activate()` e `username.Focus()` alla priorità `Background`. Il verificatore precedente considerava pronta la finestra non appena titolo, PID e foreground HWND corrispondevano. Non aspettava che Avalonia avesse assegnato il focus al campo username. Questi controlli stabilivano l’identità della finestra, ma non la disponibilità del destinatario dei due paste.

Il log del primo fallimento non contiene i contatori del trasferimento, lo stato del focus o i dettagli HWND. La race del peer è quindi una causa tecnica concreta e coerente con il codice, ma il vecchio run non permette di attribuire retroattivamente l’errore con certezza. Non è emersa evidenza di una regressione nella sessione clipboard di produzione. Il controllo finale di ripristino non era ancora stato raggiunto nel tentativo fallito.

## Correzione del verifier

`NativeAutoTypeVerification` pubblica un marker `.ready` atomico solo dopo gli eventi di attivazione/focus e la verifica sul thread UI di `target.IsActive` e `username.IsFocused`. Il processo padre elimina marker obsoleti e aspetta insieme foreground HWND, PID, titolo e marker prima di inviare input. La lettura della clipboard precedente viene eseguita prima dell’avvio del peer per ridurre l’interferenza dei processi di probe con il focus.

`VerifyWindowsRestoreAsync` controlla due impostazioni di testo, due paste, due pulizie temporanee, i due campi sintetici ricevuti e il ripristino esatto del precedente testo clipboard. Gli errori riportano handle, PID, titolo, marker e conteggi senza includere i contenuti. La logica di produzione, le verifiche di destinazione, il lease temporaneo, la pulizia e il fallback non sono stati modificati.

## Evidenze e limiti

La build Release di `SQLitePass.Desktop` per `net10.0` e `net10.0-windows10.0.17763.0` passa con zero warning. Le suite locali Debug e Release passano ciascuna 1.147/1.147. Questo ambiente non può eseguire il probe desktop nativo: `Build-AvaloniaCandidate.ps1 -VerifyDesktopIntegrations` richiede esplicitamente `RUNNER_ENVIRONMENT=github-hosted`, e il tentativo locale è stato fermato dal guard prima di avviare un candidato o modificare la clipboard. L’osservazione della correzione dipende dai due job Windows del workflow PR e dal workflow successivo su `main`.

La verifica Linux/XWayland del candidato storage `cb36dcc` è passata nel workflow post-merge [52863382574](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52863382574). Quel workflow precede la correzione Auto-Type e non vale come evidenza del nuovo marker. KeePass desktop GUI, Chrome/Edge installati, receiver esterni, cattura reale, Wayland nativo, produttori CSV e revisione indipendente mantengono le proprie verifiche separate.
