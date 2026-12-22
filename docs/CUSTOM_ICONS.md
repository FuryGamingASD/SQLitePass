# Icone personalizzate

I batch del 22 dicembre 2026 preservano e mostrano le icone personalizzate nel modello cifrato del vault e nello scambio KDBX.

- `PwEntry.CustomIconUuid` e `PwGroup.CustomIconUuid` conservano il riferimento KeePass nel payload cifrato esistente. Non è richiesta una migrazione SQLite Format 2.
- I dati delle icone non vengono lasciati nell’header leggibile: il catalogo è serializzato e cifrato nel metadata autenticato con un contesto separato.
- Sono ammessi al massimo 256 elementi, 512 KiB per immagine e 8 MiB complessivi. UUID duplicati, riferimenti mancanti, nomi vuoti o dati fuori limite vengono rifiutati prima della scrittura/importazione.
- Import/export KDBX trasferiscono UUID, nome, timestamp e bytes dell’immagine. I buffer temporanei vengono azzerati dopo l’uso; il re-key ricifra il catalogo con la nuova chiave.
- WPF e Avalonia espongono un selettore coerente per gli editor di voci e gruppi. Albero gruppi e griglia voci mostrano l’immagine associata quando il preflight riconosce un formato supportato e dimensioni entro 4096×4096/16 megapixel; il decoder è limitato a 32 px e ogni errore torna all’icona sintetica neutra.
- Il selector assegna soltanto UUID già presenti nel catalogo: non copia bytes nel payload della voce/gruppo e non crea una nuova superficie di segreti. La manutenzione selettiva/rimozione globale del catalogo resta da definire.
- KeePass XML 1.x/2.x resta un formato senza catalogo custom-icon nel flusso corrente e continua a documentare questa perdita controllata.

La verifica di riferimento per questo batch è la suite Release completa, oltre ai round-trip KDBX e al test di persistenza del metadata cifrato.
