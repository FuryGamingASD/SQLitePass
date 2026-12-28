# Icone personalizzate

La manutenzione conta i riferimenti presenti solo nelle revisioni. `VaultSecurityTests.HistoricalOnlyIconSurvivesMaintenanceRestoreAndInterchange` usa un’icona assente dalla voce corrente e referenziata soltanto da uno snapshot; verifica report, rimozione manuale, pruning per età e round-trip KDBX/XML. `AvaloniaVaultTests.SharedEditorRecoversAnEncryptedRevisionWithAttachmentAndCustomFields` verifica il ripristino UI e il salvataggio della revisione con icona. L’inventario proietta gli UUID senza materializzare password, allegati o campi personalizzati. KDBX e XML 2.x conservano i riferimenti storici; un UUID assente è rifiutato allo scambio.

La creazione da KDBX verifica anche le icone di radice e Cestino prima di creare il vault. Un UUID assente dal catalogo o un indice fuori da 0–68 interrompe la preparazione. Gli UUID validi restano collegati al catalogo cifrato dopo la riapertura.

I batch del 22 dicembre 2026 preservano, mostrano e gestiscono in sicurezza le icone personalizzate nel modello cifrato del vault e negli scambi KDBX/XML 2.x.

- `PwEntry.CustomIconUuid` e `PwGroup.CustomIconUuid` conservano il riferimento KeePass nel payload cifrato esistente. Non è richiesta una migrazione SQLite Format 2.
- I dati delle icone non vengono lasciati nell’header leggibile: il catalogo è serializzato e cifrato nel metadata autenticato con un contesto separato.
- Sono ammessi al massimo 256 elementi, 512 KiB per immagine e 8 MiB complessivi. UUID duplicati, riferimenti mancanti, nomi vuoti o dati fuori limite vengono rifiutati prima della scrittura/importazione.
- Import/export KDBX trasferiscono UUID, nome, timestamp e bytes dell’immagine. I buffer temporanei vengono azzerati dopo l’uso; il re-key ricifra il catalogo con la nuova chiave.
- WPF e Avalonia espongono un selettore coerente per gli editor di voci e gruppi. Albero gruppi e griglia voci mostrano l’immagine associata quando il preflight riconosce un formato supportato e dimensioni entro 4096×4096/16 megapixel; il decoder è limitato a 32 px e ogni errore torna all’icona sintetica neutra.
- Il selector assegna soltanto UUID già presenti nel catalogo: non copia bytes nel payload della voce/gruppo e non crea una nuova superficie di segreti.
- `InspectCustomIconMaintenanceAsync` produce un inventario autenticato con nome, timestamp e conteggio dei riferimenti da gruppi e voci. La proiezione delle voci contiene soltanto identità e UUID dell’icona, non password, note, campi personalizzati, allegati o storico.
- `RemoveUnusedCustomIconsAsync` accetta UUID scelti dal chiamante e rimuove soltanto icone senza riferimenti; può applicare anche una soglia UTC come guardia d’età. `PruneUnusedCustomIconsAsync` seleziona automaticamente solo icone non referenziate con `LastModificationTime` presente e non successivo alla soglia. Riferimenti, UUID assenti, icone recenti e icone senza timestamp sono restituiti nel risultato e restano nel catalogo.
- Le rimozioni avvengono in una singola transazione autenticata, ricifrano il catalogo e azzerano i bytes temporanei. I menu di manutenzione WPF/Avalonia mostrano prima l’inventario, consentono di selezionare solo icone non referenziate oppure di applicare il prune per età, richiedono una conferma esplicita e creano automaticamente una copia `pre-custom-icon-maintenance-*` prima della scrittura.
- KeePass XML 2.x trasferisce il catalogo con UUID, nome, timestamp e bytes Base64, entro gli stessi limiti del vault. Import/export conservano i riferimenti di gruppi, voci e revisioni; l’import unisce il catalogo nella transazione autenticata, accetta una collisione esatta e rifiuta UUID riutilizzati con dati diversi o riferimenti assenti. XML 1.x resta intenzionalmente privo di questo catalogo.
- L’XML KeePass è plaintext: il catalogo e le credenziali devono essere trattati come materiale di migrazione temporaneo, mantenuti in un percorso privato e cancellati dopo la verifica.

La verifica di riferimento per questo batch è la suite Release completa, oltre ai round-trip KDBX e al test di persistenza del metadata cifrato.
