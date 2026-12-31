# Pallamano Referto – versione Windows portatile

Questa cartella contiene il nuovo contenitore desktop Windows. La versione web esistente e il suo ramo di pubblicazione non vengono modificati.

## Obiettivi

- Conservare le pagine Razor, il motore gara e il modello di referto FIGH esistenti.
- Avviare l'interfaccia in una finestra Windows tramite WebView2.
- Avviare un server HTTP limitato a `127.0.0.1`; nessuna connessione Internet è richiesta durante l'uso.
- Conservare l'archivio gestionale nel file `Archivi/Archivio_Pallamano.db`.
- Creare copie di sicurezza locali in `Backup/`.
- Distribuire l'applicazione self-contained per Windows x64.

## Persistenza dell'archivio

L'interfaccia continua a usare le chiamate JavaScript `archiveStorage.get/set`. Nel contenitore locale queste chiamate vengono instradate agli endpoint locali e memorizzate in SQLite. Nel sito web, invece, resta attiva la persistenza browser già esistente.

## Pubblicazione

La pubblicazione finale dovrà includere anche il runtime WebView2 Fixed Version nella cartella di distribuzione, così da non dipendere dal runtime installato sul PC. Il pacchetto definitivo sarà generato e verificato da GitHub Actions prima di essere consegnato.
