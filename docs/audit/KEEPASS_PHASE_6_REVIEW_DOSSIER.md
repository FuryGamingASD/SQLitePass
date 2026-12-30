# Fase 6.4 · Dossier per la revisione indipendente

**In attesa di mandato.** Candidato tecnico esaminato il 30 dicembre 2026 dopo #281, [`2ab11ea5d9ac1b07adaf0b01a7d22bb81b0d46a8`](https://github.com/FuryGamingASD/SQLitePass/commit/2ab11ea5d9ac1b07adaf0b01a7d22bb81b0d46a8). Nessun revisore incaricato, materiale inviato a terzi o spesa sostenuta. Questo controllo delle PR verifica esiti e tracciabilità delle prove. La revisione indipendente prevista dal [piano](KEEPASS_PHASE_6_PLAN.md) resta da commissionare.

## Scopo e perimetro proposto

Valutare i confini di sicurezza e affidabilità tra storage Format 2, transazioni e recovery, import/export KDBX, autorizzazioni e isolamento delle estensioni, trigger, CLI e confini browser. Il [modello di minaccia](../THREAT_MODEL.md) definisce asset, avversari e limiti dichiarati. Questo dossier è un indice di materiale per una revisione futura e non equivale a una revisione indipendente.

## Baseline e prove già disponibili

| Area | SHA/PR e rapporto | Evidenza archiviata |
| --- | --- | --- |
| Matrice Windows/Linux 6.1 | PR #279, `2c97e93`, [rapporto piattaforme](KEEPASS_PHASE_6_PLATFORM_MATRIX.md) | Verify Windows/Linux [52707223533](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707223533) e [52707228719](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52707228719). Accessibilità nativa, session lock e altri limiti sono distinti |
| Storage 6.2 | PR #280, `d343944`, [rapporto storage](KEEPASS_PHASE_6_STORAGE_REPORT.md) | Verify [52718624776](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52718624776), Windows/Linux/Assemble, 1.126 test Release per sistema. Copie, WAL, interruzione, autenticazione e recovery |
| Interoperabilità KDBX 6.3 | PR #281, `2ab11ea`, [rapporto KDBX](KEEPASS_PHASE_6_KDBX_REPORT.md) | Import Core e KeePassLib 2.61.1.0/2.62.0.0, export e reimport profili 3.1/4.0/4.1, test 1.130/1.130. GUI KeePass resta non verificata |
| Automatizzazioni Fase 5 | PR #277, `f3b4c37`, [revisione Fase 5](KEEPASS_PHASE_5_REVIEW.md) | Quattro regressioni indipendenti e correzioni passate. La copertura del rapporto è limitata ai casi elencati lì |
| Limiti di parità | [catalogo](KEEPASS_FEATURE_CATALOG.md), [parità](KEEPASS_PARITY.md), [roadmap](KEEPASS_GAP_ROADMAP.md) | 33 complete, 14 parziali, 0 mancanti e 1 fuori ambito. Nessuna promozione da CI o interoperabilità circoscritta |

## Controllo delle PR integrate · 30 dicembre 2026

| PR | Ultimo commit PR → squash | Ultimo check riuscito → ready → merge, UTC | Verify su main |
| --- | --- | --- | --- |
| [#279](https://github.com/FuryGamingASD/SQLitePass/pull/279) | `f440ad4` → `953c387` | 08:20:09 → 08:20:23 → 08:20:27 | [52710746773](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52710746773) |
| [#280](https://github.com/FuryGamingASD/SQLitePass/pull/280) | `9975b21` → `4e353fc` | 09:48:46 → 09:48:59 → 09:49:03 | [52724618731](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52724618731) |
| [#281](https://github.com/FuryGamingASD/SQLitePass/pull/281) | `d010b6f` → `2ab11ea` | 10:52:17 → 10:52:38 → 10:52:41 | [52734818319](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52734818319) |

Per ogni PR, i file dell’ultimo commit coincidono con quelli integrati. Le differenze da `2c97e93` e `d343944` alle rispettive versioni finali riguardano solo Markdown. Su ciascuna PR risultano 11 controlli riusciti, incluso Analyze C#, due attestazioni di release escluse e il riepilogo CodeQL neutro per una configurazione mancante. Verify, CodeQL e Semgrep sono riusciti su ciascuno dei tre commit di main. Nessuna review GitHub registrata sulle tre PR. Restano distinti il controllo degli esiti e la futura revisione del prodotto.

## Verifiche ripetute su una copia pulita del candidato

Windows x64, SDK 10.0.404, restore locked. Sulla CI del candidato sono stati esaminati anche i due TRX Release (1.130/1.130 ciascuno), i quattro JSON dei benchmark, il rapporto Clipman, il manifest Linux e i log dei verifier di estensione. Il verifier UI locale ha prodotto 1.680 layout, 105 confronti di contrasto e dieci verifiche multi-vault positive. Per le misure e le esclusioni consultare i tre rapporti sopra.

- Suite Debug e Release 1.130/1.130 ciascuna.
- I casi mirati sono inclusi nella suite. La matrice separata ha superato 6/6 letture delle fixture e 6/6 degli export con KeePassLib. `git diff --check c800010 2ab11ea` superato.
- Otto test mirati KDBX superati. `git diff --check` superato.
- `ExpectedTests=1130` verificato sulla suite rilevata.
- Format 2, schema SQLite e `user_version` non cambiano.

## Limiti da mantenere espliciti

- La prova [KeePass desktop](KEEPASS_PHASE_6_KDBX_REPORT.md) resta aperta. Registrare le combinazioni effettivamente osservate.
- Gli accessi con screen reader, alto contrasto/DPI, session lock nativo, altri prodotti KeePass, server WebDAV reali e hardware restano separati nei rispettivi rapporti.
- Le 14 voci parziali contengono requisiti implementabili, limiti di formato/policy e controlli esterni. Consultare ogni voce prima di dichiarare la parità.
- I test di processo non simulano guasti di alimentazione o hardware. Il report Cobertura non è disponibile per l’errore XML `0x01` già presente in #279.

## Decisioni del committente e consegna

1. Confermare il commit candidato e il perimetro. Se cambia il codice, allegare il confronto con `2ab11ea` e aggiornare le verifiche interessate. Dichiarare le prove esterne mancanti.
2. Scegliere o approvare un revisore competente indipendente dagli autori del lavoro esaminato. Registrare ruolo, eventuali conflitti e modalità per garantire l’indipendenza. Il piano non impone un fornitore a pagamento. L’autovalutazione di Luna e un altro passaggio della CI non soddisfano la voce.
3. Concordare incarico, tempi, accessi minimi, condizioni di riservatezza, materiali condivisibili e costo eventuale. Chiedere autorizzazione esplicita prima di affidare l’incarico, trasmettere materiale o impegnare spese. Usare solo dati sintetici e riferimenti a prove privi di segreti.
4. Richiedere un rapporto datato con commit, perimetro effettivo, metodi, evidenze, limiti e rilievi ordinati per impatto. Registrare anche un eventuale esito senza rilievi. Per ogni correzione ottenere e archiviare la nuova prova.

| Ambito del mandato | Verifiche da richiedere |
| --- | --- |
| Storage e recovery | Transazioni autenticate, revisioni, lock, isolamento tra copie, errori, continuità dei commit e recupero |
| Import ed export | Compatibilità dichiarata, gestione delle perdite, limiti di risorse, protezione dei dati e pubblicazione atomica |
| Estensioni e automazione | Autorizzazione e revoca, sandbox, scadenze, separazione delle sessioni, trigger, CLI, broker browser e riempimento diretto |

**Registro da compilare dopo autorizzazione** — Inserire committente, riferimento al mandato, data, revisore e dichiarazione di indipendenza, commit e rapporto. Per ciascun rilievo conservare `ID | impatto | evidenza | responsabile | decisione motivata | PR e SHA | nuova prova | stato`. Oggi mancano incarico e rapporto. La 6.4 resta aperta. In attesa delle decisioni si possono consolidare le evidenze e classificare le 14 parziali senza chiudere 6.5.
