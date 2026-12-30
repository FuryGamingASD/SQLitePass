# SQLitePass · Revisione indipendente della Fase 5

## Esito finale · 30 dicembre 2026

**Quattro prove indipendenti superate** sul commit [f3b4c37](https://github.com/FuryGamingASD/SQLitePass/commit/f3b4c37792a5591deeb6f97853a6f731d14ebc84), dopo il merge della [PR #277](https://github.com/FuryGamingASD/SQLitePass/pull/277). Le sezioni originali sotto conservano la riproduzione su `87cb644`. Per lo stato attuale consultare il [registro della Fase 5](KEEPASS_PHASE_5_PLAN.md) e il [piano della Fase 6](KEEPASS_PHASE_6_PLAN.md).

| Prova Windows con dati sintetici | Su `87cb644` | Su `f3b4c37` | Protezione permanente |
| --- | --- | --- | --- |
| 5.3 · Policy amministrativa presente con JSON incompleto | Conteggio pubblicato e codice 0 | Policy simulata nel processo figlio, parser di produzione e credenziale valida. Codice 10, `policy_restricted`, stdout vuoto | `InvalidAdministrativePolicyFailsClosedForCli` e casi di policy valida o assente |
| 5.3 · Pipe vuota mantenuta aperta | Processo ancora in attesa a 36 e 50 s | Uscita senza EOF, codice 3 e stdout vuoto. Tempi dal lancio di 30,62 s con apphost e 30,36 s con pacchetto autonomo. Con riga parziale e limite di 1.700 ms, codice 7 dopo 1,88 s | `TimeoutCoversAnIdleRedirectedCredentialPipe` |
| 5.2 · Aperture concorrenti di copie con lo stesso VaultId | B riceveva `Busy`, poi `Duplicate`, nessun audit | Una notifica e un audit per ciascuna copia. B completa la prima richiesta e rifiuta solo il duplicato. La suite verifica anche il lock isolato | `ConcurrentVaultOpenTriggersDoNotBlockOrConsumeEachOthersEvents` e `LockingOneConcurrentVaultSessionDoesNotCancelAnotherScopesTrigger` |
| 5.1 · Client lento dopo ACK | Attesa di 9,01 s con token già scaduto | Con ritardo sintetico di 9 s, annullamento a 5,004 s per `Authorized` e 5,001 s per `ClientNotInstalled`. Directory di staging rimosse in entrambi i casi | `SQLitePass.Extension.Verification` con client pubblicato |

I test aggiuntivi sono stati eseguiti in copie isolate. Per la prova dopo ACK sono stati riutilizzati il client e il verifier di prova precedenti con il launcher aggiornato. Il verifier standard di #277 ha superato anche sandbox, cambio di identità, pulizia dopo crash, timeout, autorizzazione e diniego. Le durate sono misure di questa esecuzione e includono l’avvio del processo per la CLI.

Su archivio pulito del commit, SDK 10.0.404 e restore locked, le due build Release con `--warnaserror` sono passate senza avvisi o errori. I TRX riportano **1.123/1.123** sia in Debug sia in Release, inclusi 25 test merge, 13 WebDAV, 15 CLI e 14 trigger Core. Le prove indipendenti non si sommano al totale. Il run locale `phase5-review-20261229-235226699` documenta 1.680 layout, 105 coppie di contrasto e dieci verifiche multi-vault positive. Separatamente, `trigger-rules-results.json` conferma nomi accessibili, rifiuto della soglia invalida, creazione, modifica, attivazione, anteprima, eliminazione, persistenza dopo riapertura e un record di audit conservato.

Le prove locali sono Windows. Per Linux fa fede la CI. Sulla PR sono riusciti 11 controlli, incluso Analyze C#. Il riepilogo CodeQL era neutro per una configurazione mancante e le due attestazioni di release erano escluse. Su main sono riusciti [Verify](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52628093541), [CodeQL](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52628093373) e [Semgrep](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52628093399). Questo controllo conclude la Fase 5 nel perimetro documentato. Restano separati l’audit WebDAV reale e la revisione più ampia prevista in 6.4.

## Rapporto originale su `87cb644`

**Verdetto del 29 dicembre 2026** — Riaprire 5.1, 5.2 e 5.3 sui casi sotto. La matrice 5.4 è presente ma contiene dati superati. Prima di procedere con la Fase 6 servono regressioni permanenti e una nuova verifica di main. La revisione riguarda il commit indicato sotto. Le correzioni successive richiedono una verifica separata.

Base di verifica [87cb644](https://github.com/FuryGamingASD/SQLitePass/commit/87cb6445c089085fbf15e2b9adac1de58b416cd7), SDK 10.0.404, Windows. Le PR [#273](https://github.com/FuryGamingASD/SQLitePass/pull/273), [#274](https://github.com/FuryGamingASD/SQLitePass/pull/274) e [#275](https://github.com/FuryGamingASD/SQLitePass/pull/275) sono integrate. Ogni PR mostra 11 check riusciti, un riepilogo CodeQL neutro e due attestazioni di release escluse. Verifiche Linux tramite CI. Test indipendenti in copie temporanee, con dati sintetici.

## Come usare il rapporto

Ripetere le quattro prove con dati sintetici sul commit delle correzioni e poi su `main` dopo il merge. Dare priorità alla policy della CLI. Per ogni caso registrare nel [piano della Fase 5](KEEPASS_PHASE_5_PLAN.md) e in [HANDOFF.md](../../HANDOFF.md) il test permanente, il sistema operativo, il risultato, la PR e lo SHA verificato. Conservare qui i risultati originali per il confronto.

## 5.3 · Policy macchina non valida

- Il [piano, riga 63](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/docs/audit/KEEPASS_PHASE_5_PLAN.md#L63) richiede di rifiutare l’apertura. Il [percorso CLI](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/SQLitePass.Cli/Program.cs#L156-L175) apre direttamente la sessione. Anche `VaultSession.OpenAsync` non controlla la policy.
- In una build isolata è stata simulata solo la sorgente della configurazione di sistema. La sorgente restituisce una policy presente con JSON incompleto. Il parser di produzione restituisce `CanOpenVault=false`. Con vault sintetico e credenziale valida il processo CLI termina con codice 0 e restituisce il conteggio. Nessuna modifica al registro o alla policy della postazione.
- Verificare che una policy presente ma non valida o illeggibile neghi l’apertura, con stdout vuoto e un errore con codice stabile e senza dati sensibili. Coprire anche policy assente e valida. Il test richiede che il processo figlio usi la stessa sorgente simulata. Evitare opzioni CLI o variabili d’ambiente di produzione che permettano di ignorare la policy.

## 5.3 · Pipe Windows senza input

- Eseguire `vault summary --file <file-sintetico-esistente> --credential-stdin` con stdin reindirizzato. Lasciare aperto il lato scrittura senza inviare dati. Non usare dati reali. Qui basta un file sintetico perché l’attesa precede l’autenticazione.
- L’apphost era ancora in attesa a 36 secondi, il pacchetto autonomo a 50. Entrambi sono usciti con codice 3 solo dopo la chiusura dell’input. Il limite documentato è 30 secondi, indipendente da `--timeout-ms`.
- Verificare che la [lettura Windows](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/SQLitePass.Cli/Program.cs#L292-L306) si interrompa senza EOF. Provare pipe vuota, riga parziale, annullamento, EOF, input regolare e rilascio del processo. Ripetere su Windows e Linux. Il test SIGINT della suite esce subito su Windows.

## 5.2 · Aperture concorrenti di due copie

- [AppSettingsManager](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/SQLitePass.Core/Services/AppSettingsManager.cs#L63-L67) condivide un servizio. Nel [dispatch](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/SQLitePass.Core/Services/VaultTriggerAutomationService.cs#L203-L205) la sessione viene registrata prima di prendere il semaforo globale. Se A sta contando, B riceve `Busy`. Un nuovo tentativo di B restituisce `Duplicate`. Entrambe le UI mostrano un errore solo per `AuditUnavailable`.
- Prova ripetuta anche col Core originale. Due scope, stesso VaultId, sessioni distinte, soglie soddisfatte. Una notifica per A, zero notifiche e zero audit per B. Il caso è stato riprodotto sul servizio condiviso, senza simulare interazioni grafiche.
- Garantire una gestione indipendente degli eventi e deduplicare soltanto l’evento già preso in carico. Attesi una sola notifica e un solo audit per ciascuna sessione. Verificare anche la chiusura o revoca di una sola sessione durante il conteggio.

## 5.1 · Termine del client Windows dopo ACK

- Nel sample sintetico ritardare di 9 secondi l’uscita subito dopo l’invio dell’ACK valido. Nel verifier usare dopo l’ACK lo stesso token di 5 secondi della [UI Avalonia](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/SQLitePass.Desktop/VaultWindow.Extensions.cs#L101-L105). Non modificare il launcher.
- Misurati 9,01 secondi sia con `Authorized` sia con `ClientNotInstalled`. L’attesa termina normalmente con il token già annullato. Il ramo Windows di [WaitForExitAsync](https://github.com/FuryGamingASD/SQLitePass/blob/87cb6445c089085fbf15e2b9adac1de58b416cd7/SQLitePass.Desktop/Services/ExtensionClientSandbox.cs#L176-L192) attende il processo senza scadenza dentro `Task.Run`. Il token non interrompe un’attesa nativa già iniziata.
- Richiedere timeout effettivo, terminazione del client e pulizia di job, handle e directory. Provare successo, rifiuto, processo lento e annullamento. La prova distinta con client silenzioso prima della richiesta ha rispettato la scadenza di 30 secondi. Il verifier standard di sandbox, cambio identità, crash, autorizzazione e diniego è passato.

## 5.4 · Documenti da riconciliare dopo le correzioni

- `KEEPASS_PARITY.md` righe 409, 421–422, 444 e 472 riporta ancora nessun contratto, 30 complete e 3 mancanti e Fase 5 a 0/4. Le quattro caselle alle righe 543–546 sono invece selezionate.
- `KEEPASS_AUTOMATION_COMPATIBILITY.md` righe 16 e 25 riporta CI pendente e CLI mancante. La PR #275 è già integrata. In `KEEPASS_GAP_ROADMAP.md` le righe 5.3 e 5.4 sono duplicate rispetto a quella combinata.
- Le marcature del catalogo sommano 33 complete, 14 parziali, 0 mancanti e 1 fuori ambito. Sono i conteggi dichiarati. Riconciliare le marcature con le prove e aggiornare guida, piano e HANDOFF con SHA integrati e prossima voce. Preservare le undici righe permanenti e i limiti manuali già documentati.

## Test locali aggiuntivi

I metodi seguenti usano gli helper privati delle rispettive classi di test. Non fanno parte dei 1.117 test della suite. Per la prova di policy usare esclusivamente una build isolata in cui la sorgente di test restituisce `MachinePolicySourceData(true, "{")` anche al processo figlio. La prova non va eseguita alterando le impostazioni del computer.

### CliProcessTests.cs

```csharp
    [Fact]
    public async Task ReviewMalformedMachinePolicyRefusesSummary()
    {
        await using CliVault vault = await CliVault.CreateAsync();
        var state=MachinePolicyManager.LoadSystemPolicy();
        Assert.True(state.IsPresent);
        Assert.False(state.CanOpenVault);
        var result=await RunCliAsync(["vault", "summary", "--file", vault.Path, "--credential-stdin"],Credential+"\n");
        Assert.True(result.ExitCode!=0 && string.IsNullOrEmpty(result.StandardOutput),
            $"CanOpenVault={state.CanOpenVault}, exit={result.ExitCode}, aggregate emitted={result.StandardOutput.Contains("activeEntryCount")}");
    }
```

### VaultTriggerAutomationTests.cs

```csharp
    [Fact]
    public async Task ReviewTwoIndependentVaultsBothDispatch()
    {
        using var fixture = new SettingsFixture();
        var service = new VaultTriggerAutomationService(fixture.Store);
        Guid scopeA=Guid.NewGuid(), scopeB=Guid.NewGuid(), vault=Guid.NewGuid(), sessionB=Guid.NewGuid();
        foreach(var scope in new[] {scopeA,scopeB})
        {
            var rule=service.CreateRule(scope,vault,0);
            Assert.True(service.SetEnabled(scope,vault,rule.Id,true));
        }
        int a=0,b=0;
        var pending=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first=service.DispatchVaultOpenedAsync(scopeA,vault,Guid.NewGuid(),_=>pending.Task,()=>true,()=>a++);
        var second=await service.DispatchVaultOpenedAsync(scopeB,vault,sessionB,_=>Task.FromResult(1),()=>true,()=>b++);
        pending.SetResult(1);
        await first;
        var retry=await service.DispatchVaultOpenedAsync(scopeB,vault,sessionB,_=>Task.FromResult(1),()=>true,()=>b++);
        int records=service.GetRecentAudit(scopeB,vault).Count;
        Assert.True(a==1 && b==1 && records==1,$"Notifications A={a}, B={b}, B status={second.Status}, retry={retry.Status}, B audit={records}");
    }
```

## Controlli sul commit integrato

- [Verify](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52610693159), [CodeQL](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52610693141) e [Semgrep](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52610693151) riusciti.
- Restore locked, build Release shared e WPF con `--warnaserror` senza errori o avvisi, Debug e Release 1.117/1.117 ciascuna. Inclusi 38 test merge e WebDAV. Verificati anche la pubblicazione CLI Windows e il verifier di isolamento.
- Verifier WPF 1.680 layout e 10/10 controlli multi-vault. Nel set di rendering di `SQLitePass.UI.Verification/Program.cs` non figura la nuova finestra WPF delle regole. Il test di accessibilità `AvaloniaTriggerRulesWindowTests` copre l’altro client. Aggiungere una prova specifica WPF.
