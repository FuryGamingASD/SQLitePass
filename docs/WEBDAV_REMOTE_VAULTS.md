# Vault remoti WebDAV

SQLitePass supporta il trasferimento e l’apertura da una risorsa WebDAV tramite HTTPS. Il database remoto rimane un file cifrato Format 2. Ogni sessione SQLite viene aperta su una copia locale verificata, mai direttamente sulla connessione di rete.

## Flussi nell’interfaccia

Nella schermata di accesso, **Trasferimento vault WebDAV** consente di indicare l’URL del file, le credenziali WebDAV facoltative e il percorso locale della copia. SQLitePass scarica il file, verifica la versione remota, l’integrità SQLite, `FormatVersion=2`, `PRAGMA user_version=2`, la credenziale del vault e il contenuto autenticato. Solo dopo questi controlli pubblica la copia in un percorso locale libero e la apre nella normale sessione locale. Una copia locale esistente non viene sostituita.

Con un vault già aperto, lo stesso comando permette di caricare lo snapshot verificato del vault corrente o di scaricare una copia remota. L’upload richiede una conferma prima di sostituire una risorsa esistente. Una copia remota esistente deve autenticarsi con la credenziale corrente e avere lo stesso `VaultId`; la semplice somiglianza dell’URL o dell’ETag non autorizza la sostituzione.

## Profilo WebDAV supportato

- URL assoluto HTTPS a una risorsa file. Credenziali, query e frammenti nell’URL sono rifiutati.
- WebDAV class 2 con lock esclusivo a profondità zero e ETag forti. Il client non segue redirect, non conserva cookie e non usa credenziali predefinite del sistema.
- Nessuna credenziale WebDAV viene salvata nelle impostazioni, nell’URL o nei log. La password del vault non viene inviata al server WebDAV.
- Limite per trasferimento di 4 GiB, timeout standard di 30 secondi per richiesta e 30 minuti per il trasferimento. La cancellazione interrompe l’operazione e lo staging locale viene rimosso quando il processo può completare la pulizia.
- Il server deve implementare `OPTIONS`, `HEAD`, `GET`, `PUT`, `LOCK`, `UNLOCK`, `COPY`, `MOVE` e `DELETE` con le precondizioni HTTP/WebDAV richieste dal profilo. Server class 1 o privi di ETag forti vengono rifiutati.

## Pubblicazione e recupero

L’upload prende uno snapshot tramite SQLite Online Backup, anche con WAL attivo. Prima della pubblicazione invia il contenuto a un URL di staging univoco creato con `If-None-Match: *`, rilegge l’oggetto e confronta dimensione e hash SHA-256. Per un file remoto esistente il client scarica e autentica la versione attesa, verifica il `VaultId`, acquisisce il lock, crea una recovery copy remota con `COPY` senza sovrascrittura e ne verifica la corrispondenza byte per byte. Il lock viene riacquisito e la versione della destinazione viene ricontrollata prima del `MOVE` condizionale. Dopo la pubblicazione, il client legge un ETag forte, esegue un GET condizionale con `If-Match` e confronta dimensione e SHA-256 con lo snapshot. Un HEAD successivo deve restituire lo stesso ETag. Se la risorsa cambia tra il GET finale e quel HEAD, l’upload termina con conflitto e non restituisce la versione concorrente non verificata. La versione restituita al chiamante corrisponde quindi ai byte autenticati e verificati.

Gli ETag e i lock impediscono al client di procedere su una versione che cambia durante la pubblicazione. Un conflitto interrompe l’operazione e richiede di scaricare la versione corrente e risolvere la divergenza. Le recovery copy remote hanno un nome `.sqlitepass-recovery-<id>.kpd` e restano sul server finché l’utente o l’amministratore non le rimuove. Se la risposta di una richiesta si perde, SQLitePass verifica i byte della destinazione prima di dichiarare il commit. Se la rete o il server impediscono la pulizia, può restare uno staging remoto orfano; non viene considerato il vault pubblicato.

Il download usa `If-Match` con l’ETag forte letto prima del trasferimento e ricontrolla lo stesso ETag dopo il trasferimento. La copia cifrata viene verificata in staging privato e pubblicata localmente solo a controlli completati e se il percorso finale resta libero.

## Limiti e verifiche

WebDAV è l’unico trasporto remoto implementato in questa fase. SMB, SFTP, HTTP non cifrato, URL `file:` e altri backend non sono dichiarati supportati. SQLitePass non mantiene sessioni remote, non sincronizza in background e non risolve conflitti tra più copie automaticamente. L’upload della versione corrente è un’azione esplicita dell’utente.

I test sintetici coprono upload parziale, verifica hash, revoca delle credenziali, timeout, lock revocato, ETag debole, server senza class 2, mutazioni concorrenti prima e dopo il GET finale, autenticazione, apertura della copia Format 2 e mancata pubblicazione con credenziale errata. `WebDavVaultProviderTests` passa **13/13**; le suite Debug/Release complete passano **1.083/1.083**.

La [revisione indipendente su `8f7cd5e`](audit/KEEPASS_PHASE_4_PLAN.md) ha simulato un secondo client che ripubblica una copia cifrata valida dopo il GET finale. Il client non ha accettato il nuovo ETag come versione verificata. Una prova separata ha interrotto la connettività prima di download e upload. Nessuna copia locale pubblicata, snapshot e byte remoti invariati, ETag confermato alla riconnessione.

**Audit con server reale ancora aperto.** Usare un vault e un account sintetici. Registrare server, versione e risultati di apertura, upload, lock, sostituzione concorrente e recupero della copia precedente. Verificare che un trasferimento interrotto non pubblichi una copia incompleta. Omettere credenziali, token e URL privati dal report.

Il profilo si basa sulle semantiche di lock e condizioni di [RFC 4918](https://www.rfc-editor.org/rfc/rfc4918) e sulle precondizioni HTTP di [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110).
