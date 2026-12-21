# Associazioni Auto-Type per finestra

Nell’editor della voce, aprire **Auto-Type → Associazioni finestra**. Aggiungere i filtri nell’ordine desiderato. Il primo filtro corrispondente sceglie la sequenza. Una sequenza vuota usa quella predefinita della voce. È possibile spostare o eliminare le associazioni prima di confermare il dialogo e salvare la voce.

Un filtro normale corrisponde al titolo completo e accetta `*` in qualsiasi posizione. Il confronto ignora le maiuscole. La forma `//espressione//` usa le espressioni regolari .NET senza backtracking, con timeout di 100 ms. Lookaround e riferimenti all’indietro vengono rifiutati. I segnaposto nei filtri non vengono espansi e i filtri normali con parentesi graffe vengono rifiutati. Sono ammessi 64 filtri per voce, 1.024 unità UTF-16 per filtro e 4.096 per sequenza.

L’invocazione globale considera anche le associazioni oltre al titolo e all’host URL già supportati. Se più voci corrispondono, scegliere esplicitamente una voce nell’elenco filtrabile. Il dialogo mostra titolo, nome utente e identificatore per distinguere voci omonime. Dopo la scelta viene richiesta la conferma della destinazione. Oltre 100 corrispondenze l’elenco non viene mostrato e occorre avviare Auto-Type dalla voce selezionata. I controlli su processo, titolo, focus e revisione restano attivi. Le sequenze sono validate al salvataggio quando Auto-Type è abilitato. Una sequenza può contenere testo in chiaro, quindi va trattata come un segreto.

Le associazioni sono salvate nel payload cifrato della voce e nello storico. Le viste della griglia le escludono. Import ed export KDBX e XML KeePass 2.x le conservano entro i limiti indicati. Un import KDBX oltre 64 associazioni conserva le prime 64, disabilita Auto-Type e segnala le associazioni omesse. Un filtro o una sequenza non supportati disabilitano Auto-Type durante l’import. Per XML, più di 64 associazioni comportano il rifiuto dell’import. Le associazioni non autenticano l’origine di una pagina web.

La sequenza supporta `{GROUP_NOTES}`, che inserisce le note del gruppo direttamente contenitore della voce. SQLitePass carica le note insieme alla voce confermata e le elimina dal contesto Auto-Type al termine. Resta il limite di 4.096 unità UTF-16 sul testo espanso, quindi note più lunghe non possono essere inviate con una singola sequenza.

Restano da implementare l’espansione dei segnaposto nei filtri e l’offuscamento a due canali. [Guida Auto-Type KeePass](https://keepass.info/help/base/autotype.html).
