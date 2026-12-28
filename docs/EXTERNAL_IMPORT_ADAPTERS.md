# Adapter per import esterni

SQLitePass mantiene i formati del vault e i parser KeePass esistenti separati dagli import di altri prodotti. Gli adapter sono registrati in `ExternalImportAdapterRegistry` e producono soltanto `PwEntry` temporanei; il salvataggio successivo continua a passare da `ImportEntriesAsync`, con transazione, controllo delle revisioni, limiti e pulizia dei segreti già esistenti.

## Formati disponibili

| Adapter | Campi standard | Percorso gruppo | Dati non mappati |
| --- | --- | --- | --- |
| Bitwarden JSON | `name`, `login.username`, `login.password`, prima URI | `folders` annidate via `folderId` | JSON originale, tipo, URI aggiuntivi, carte/identità e custom fields protetti |
| LastPass CSV | `name`, `username`, `password`, `url`, `extra` | `grouping` | custom fields protetti |
| 1Password CSV | `title`, `username`, `password`, `website`, `notes`, `tags` | `vault` | custom fields protetti |
| Dashlane CSV | `name`, `username`, `password`, `url`, `note` | `collections` | custom fields protetti |
| Keeper CSV | `Title`, `Login`, `Password`, `Website Address`, `Notes` | `Folder` | custom fields protetti |
| Password Safe XML | `title`, `username`, `password`, `url`, `notes` | `group` dotted path | source-specific and XML custom fields protetti |
| Enpass JSON | `title`, `fields.username`, `fields.password`, `fields.website` | first `folders` title | original item, TOTP and fields senza equivalente protetti |
| Mozilla Bookmarks JSON | bookmark `title`, `uri`, `description`, `tags` | Firefox Places containers | nessun segreto; nodi non-bookmark ignorati |
| Firefox Password Exporter CSV | `hostname`, `username`, `password` | non presente | form metadata nelle note; export cifrati/obfuscati rifiutati |

## CodeWallet TXT KeePass

KeePass's built-in CodeWallet TXT boundary is available as a separate import command in both desktop clients. The parser accepts the bounded UTF-16LE format with its fixed KeePass record separator, maps `Title`/`Name`, `User Name`/`Username`, `Password`, `URL` and `Notes`, and preserves unrecognized `Name: value` fields as protected custom fields. Continuation lines remain multiline values. Invalid encoding, malformed records, field names over 256 characters, values over 1 MiB and more than 100,000 records are rejected before the import plan is materialized. CodeWallet TXT does not carry groups, attachments, history or Auto-Type data.

## Password Safe XML

Password Safe XML is exposed as a separate bounded import command in both desktop clients. The parser requires the `passwordsafe` root, maps `title`, `username`, `password`, `url`, `notes` and the dotted `group` path, and accepts the documented creation/access/expiry timestamps. Password Safe source-specific values such as `twofactorkey`, `email`, `autotype`, `runcommand`, `symbols` and `kbshortcut`, plus XML custom fields, are retained as protected custom fields for review; they are never interpreted or executed. DTDs, external entities, duplicate custom names, invalid dates/booleans, control characters, oversized fields and more than 100,000 entries are rejected before materialization. The fixture and tests use synthetic values only.

## Enpass JSON, Mozilla Bookmarks JSON e Firefox Password Exporter CSV

I tre formati sono esposti come comandi separati in entrambi i client. Enpass JSON richiede un array `items`, ricostruisce la prima cartella, mappa i campi `username`, `password`, `url`/`website` e conserva l’elemento JSON originale in un custom field protetto; TOTP e attributi non rappresentati restano nelle note. Mozilla Bookmarks legge i nodi Firefox Places `text/x-moz-place`, crea voci URL-only e conserva percorso dei container, descrizione e tag; non tratta mai un bookmark come credenziale. Password Exporter richiede le sette colonne documentate, mappa `hostname`/utente/password e conserva i metadati del form nelle note; header `Encrypted: true` viene rifiutato. Tutti i parser hanno limite 32 MiB/100.000 voci, rifiutano JSON malformato, CSV ambiguo, controlli invalidi e valori oltre i limiti; fixture e test usano solo valori sintetici.

Le intestazioni sono confrontate senza distinzione tra maiuscole e minuscole e con spazi normalizzati. `username` e `password` sono obbligatori; il titolo può essere ricavato dall’host dell’URL o dal nome utente. L’export CSV moderno di 1Password espone anche `tags`, che viene trasferito nel campo tag nativo; `one-time password`, stato preferito/archiviato e altri campi senza equivalente vengono mantenuti come custom fields protetti. Il template CSV Dashlane usa `name`, `username`, `password`, `url`, `note` e `collections`; `otpSecret`, il tipo dell’elemento e le altre colonne senza equivalente restano protetti. Il CSV Keeper usa `Folder`, `Title`, `Login`, `Password`, `Website Address`, `Notes`, `Shared Folder` e colonne custom; il percorso `Folder` viene trasferito al contesto gruppo e le colonne non mappate restano protette. Intestazioni duplicate, righe con un numero di colonne errato, nomi di colonna oltre 256 caratteri e formati incompleti vengono rifiutati prima di creare il piano di importazione.

L’import Bitwarden accetta solo JSON non cifrato bounded. Ricostruisce percorsi di cartelle fino a 32 livelli, rifiuta duplicati, cicli e genitori mancanti, mantiene la prima URI come URL nativo e conserva le URI ulteriori, il tipo sorgente, i campi carta/identità e il JSON originale in campi custom protetti. I tipi non rappresentati restano disponibili per revisione e non vengono promossi a credenziali native.

Gli adapter riusano il parser CSV bounded: massimo 32 MiB, 100.000 record, 256 colonne e 1 MiB per cella. Le colonne non riconosciute vengono conservate come campi custom protetti, così l’import non scarta silenziosamente dati del prodotto sorgente. Allegati, storico e tipi non rappresentati dal CSV non possono essere ricostruiti. Il vecchio export tab-delimited senza intestazioni di 1PW/1Password Pro dispone ora di un profilo esplicito nelle UI: imposta tabulazione, qualificatore `"`, nessuna intestazione e disattiva gli escape backslash. Poiché KeePass richiede l’ordine originale ma la documentazione pubblica non definisce un ordine stabile, ogni colonna deve essere associata manualmente; l’app non auto-rileva né interpreta l’ordine per supposizione.

## Limiti e sicurezza

I file CSV contengono credenziali in chiaro. L’interfaccia mostra un riepilogo e chiede conferma prima della scrittura; dopo l’operazione i record temporanei vengono cancellati dal flusso UI. Il registry non apre file, non avvia processi e non modifica il vault: riceve testo già letto dal confine di importazione e restituisce dati transitori da validare e salvare.

L’adapter registry è estendibile per altri formati documentati, ma ogni nuovo formato deve aggiungere mapping espliciti, limiti, fixture sintetiche, test di input ambiguo e una nota sulle perdite controllate. La verifica con il prodotto sorgente reale resta un gate di interoperabilità separato. Per l’elenco dei formati integrati KeePass, vedere la [documentazione ufficiale di import/export](https://keepass.info/help/base/importexport.html).

## Inventario esteso KeePass

Il [catalogo dei provider](KEEPASS_IMPORT_INVENTORY.md) documenta anche i profili file aggiuntivi, KDB 1.x, il recupero KDBX e gli import Windows assistiti. I dati vengono verificati prima della transazione e i campi non rappresentati sono protetti quando disponibili.
