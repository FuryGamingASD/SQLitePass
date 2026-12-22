# Icone personalizzate

Il batch del 22 dicembre 2026 preserva le icone personalizzate nel modello cifrato del vault e nello scambio KDBX.

- `PwEntry.CustomIconUuid` e `PwGroup.CustomIconUuid` conservano il riferimento KeePass nel payload cifrato esistente. Non è richiesta una migrazione SQLite Format 2.
- I dati delle icone non vengono lasciati nell’header leggibile: il catalogo è serializzato e cifrato nel metadata autenticato con un contesto separato.
- Sono ammessi al massimo 256 elementi, 512 KiB per immagine e 8 MiB complessivi. UUID duplicati, riferimenti mancanti, nomi vuoti o dati fuori limite vengono rifiutati prima della scrittura/importazione.
- Import/export KDBX trasferiscono UUID, nome, timestamp e bytes dell’immagine. I buffer temporanei vengono azzerati dopo l’uso; il re-key ricifra il catalogo con la nuova chiave.
- Il batch non abilita ancora la selezione delle icone nelle finestre WPF/Avalonia né la visualizzazione in albero/griglia. Il prossimo gate deve aggiungere un selettore coerente e una preview con decoding limitato e fallback neutro.
- KeePass XML 1.x/2.x resta un formato senza catalogo custom-icon nel flusso corrente e continua a documentare questa perdita controllata.

La verifica di riferimento per questo batch è la suite Release completa, oltre ai round-trip KDBX e al test di persistenza del metadata cifrato.
