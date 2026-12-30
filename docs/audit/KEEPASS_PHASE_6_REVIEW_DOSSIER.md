# Dossier preliminare per la revisione indipendente della Fase 6

**Stato** — Preparazione tecnica locale. Nessun revisore è stato incaricato, nessun materiale è stato inviato e nessuna spesa è stata sostenuta. L’incarico richiede autorizzazione esplicita secondo il [piano della Fase 6](KEEPASS_PHASE_6_PLAN.md). Aggiornare questo dossier sul commit integrato prima di proporre il mandato.

## Scopo e perimetro proposto

Valutare i confini di sicurezza e affidabilità tra storage Format 2, transazioni e recovery, import/export KDBX, autorizzazioni e isolamento delle estensioni, trigger, CLI e confini browser. Il [modello di minaccia](../THREAT_MODEL.md) definisce asset, avversari e limiti dichiarati. Questo dossier è un indice di materiale per una revisione futura e non equivale a una revisione indipendente.

## Baseline e prove già disponibili

| Area | SHA/PR e rapporto | Evidenza archiviata |
| --- | --- | --- |
| Matrice Windows/Linux 6.1 | PR #279, `2c97e93`, [rapporto piattaforme](KEEPASS_PHASE_6_PLATFORM_MATRIX.md) | Verify Windows/Linux [52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) e [52707228719](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707228719). Accessibilità nativa, session lock e altri limiti sono distinti |
| Storage 6.2 | PR #280, `d343944`, [rapporto storage](KEEPASS_PHASE_6_STORAGE_REPORT.md) | Verify [52718624776](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52718624776), Windows/Linux/Assemble, 1.126 test Release per sistema. Copie, WAL, interruzione, autenticazione e recovery |
| Interoperabilità KDBX 6.3 | PR #281, `codex/phase6-kdbx-real-interop`, [rapporto KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md) | Import Core e KeePassLib 2.61.1.0/2.62.0.0, export e reimport profili 3.1/4.0/4.1, test 1.130/1.130. GUI KeePass resta non verificata |
| Automatizzazioni Fase 5 | PR #277, `f3b4c37`, [revisione Fase 5](KEEPASS_PHASE_5_REVIEW.md) | Quattro regressioni indipendenti e correzioni passate. La copertura del rapporto è limitata ai casi elencati lì |
| Limiti di parità | [catalogo](KEEPASS_FEATURE_CATALOG.md), [parità](KEEPASS_PARITY.md), [roadmap](KEEPASS_GAP_ROADMAP.md) | 33 complete, 14 parziali, 0 mancanti e 1 fuori ambito. Nessuna promozione da CI o interoperabilità circoscritta |

## Verifiche finali locali 6.3

- Suite Debug e Release 1.130/1.130 ciascuna.
- Build Release shared e Legacy WPF con `--warnaserror`, zero warning.
- Otto test mirati KDBX superati. `git diff --check` superato.
- `ExpectedTests=1130` verificato sulla suite rilevata.
- Format 2, schema SQLite e `user_version` non cambiano.

## Limiti da mantenere espliciti

- L’apertura della GUI KeePass non è stata eseguita. La sessione non espone una finestra targettabile e la skill `computer-use` vieta l’automazione di password manager. KeePassLib/Core non sostituiscono il controllo GUI.
- Gli accessi con screen reader, alto contrasto/DPI, session lock nativo, altri prodotti KeePass, server WebDAV reali e hardware restano separati nei rispettivi rapporti.
- Le 14 voci parziali contengono requisiti implementabili, limiti di formato/policy e controlli esterni. Consultare ogni voce prima di dichiarare la parità.
- I test di processo non simulano guasti di alimentazione o hardware. Il report Cobertura non è disponibile per l’errore XML `0x01` già presente in #279.

## Condizione per avviare la revisione

Il committente deve autorizzare il mandato e l’eventuale spesa, scegliere o approvare il revisore indipendente e confermare la versione candidata. Dopo l’autorizzazione, registrare nome/ruolo del revisore, indipendenza, perimetro concordato, data, rapporto ricevuto, ciascun rilievo, decisione, PR e nuova prova. Fino a quel momento lo stato 6.4 resta in attesa. La Fase 7 non è iniziata.
