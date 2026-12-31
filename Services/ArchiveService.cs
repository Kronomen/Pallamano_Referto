using System.Text.Json;
using Microsoft.JSInterop;
using RefertoPallamano_Blazor.Models;

namespace RefertoPallamano_Blazor.Services;

public sealed class ArchiveService(IJSRuntime js)
{
    private const string StorageKey = "refertoPallamanoArchiveV1";
    private const string BackupKey = "refertoPallamanoArchiveBackupV1";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    public ArchiveDatabase Data { get; private set; } = new();
    public bool IsLoaded { get; private set; }
    public string? LoadError { get; private set; }
    public event Action? Changed;

    public async Task InitializeAsync()
    {
        if (IsLoaded) return;
        try
        {
            var json = await js.InvokeAsync<string?>("archiveStorage.get", StorageKey);
            if (!string.IsNullOrWhiteSpace(json))
            {
                Data = JsonSerializer.Deserialize<ArchiveDatabase>(json, JsonOptions)
                    ?? throw new InvalidDataException("L'archivio locale è vuoto o non valido.");
                ValidateCollections(Data, "L'archivio locale");
            }
            else
            {
                // Il catalogo iniziale viene caricato soltanto quando il database
                // locale conferma che non esiste ancora un archivio salvato.
                var seedJson = await js.InvokeAsync<string?>("archiveStorage.getSeed");
                if (!string.IsNullOrWhiteSpace(seedJson))
                    Data = JsonSerializer.Deserialize<ArchiveDatabase>(seedJson, JsonOptions) ?? new ArchiveDatabase();
            }
        }
        catch (Exception ex)
        {
            // Non sostituire mai un archivio esistente con uno vuoto in caso di
            // errore di lettura, rete locale o JSON danneggiato.
            LoadError = "Impossibile leggere l'archivio locale. I dati non sono stati modificati. Dettaglio: " + ex.Message;
            IsLoaded = false;
            return;
        }
        UpgradeSchema();
        // Non reinserire stagioni o campionati predefiniti quando l'utente
        // ha legittimamente svuotato gli elenchi: i dati restano interamente
        // configurabili e l'archivio rispecchia esattamente le scelte salvate.
        IsLoaded = true;
        LoadError = null;
        await SaveAsync();
    }


    private static void ValidateCollections(ArchiveDatabase database, string source)
    {
        // Un campo assente in un vecchio schema conserva l'elenco inizializzato
        // dal modello; un campo esplicitamente null indica invece un archivio
        // incompleto/corrotto e non deve essere trasformato in un elenco vuoto.
        if (database.Championships is null || database.Seasons is null ||
            database.Teams is null || database.People is null || database.TeamEntries is null)
            throw new InvalidDataException($"{source}: struttura incompleta (uno o più elenchi risultano null). I dati esistenti non sono stati modificati.");

        if (database.Championships.Any(x => x is null) || database.Seasons.Any(x => x is null) ||
            database.Teams.Any(x => x is null) || database.People.Any(x => x is null) ||
            database.TeamEntries.Any(x => x is null))
            throw new InvalidDataException($"{source}: contiene record null o incompleti. I dati esistenti non sono stati modificati.");

        // Gli identificativi sono le chiavi dei collegamenti: devono essere presenti
        // e univoci prima di costruire gli insiemi usati per validare le associazioni.
        ValidateIds(database.Championships.Select(x => x.Id), "campionati", source);
        ValidateIds(database.Seasons.Select(x => x.Id), "stagioni", source);
        ValidateIds(database.Teams.Select(x => x.Id), "squadre", source);
        ValidateIds(database.People.Select(x => x.Id), "persone", source);
        ValidateIds(database.TeamEntries.Select(x => x.Id), "iscrizioni", source);

        if (database.People.Any(x => x.PersonType is not ("PLAYER" or "OFFICIAL")))
            throw new InvalidDataException($"{source}: contiene una persona con tipo non riconosciuto.");

        // Verifica i collegamenti prima di caricare o sostituire un archivio:
        // una voce orfana renderebbe incoerenti le rose e le iscrizioni.
        var championshipIds = database.Championships.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var seasonIds = database.Seasons.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var teamIds = database.Teams.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var personIds = database.People.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var entry in database.TeamEntries)
        {
            if (string.IsNullOrWhiteSpace(entry.TeamId) || !teamIds.Contains(entry.TeamId) ||
                string.IsNullOrWhiteSpace(entry.ChampionshipId) || !championshipIds.Contains(entry.ChampionshipId) ||
                string.IsNullOrWhiteSpace(entry.SeasonId) || !seasonIds.Contains(entry.SeasonId))
                throw new InvalidDataException($"{source}: un'iscrizione richiama una squadra, un campionato o una stagione inesistente. I dati non sono stati modificati.");

            if (entry.EntryType == "TEAM")
            {
                if (!string.IsNullOrWhiteSpace(entry.PersonId))
                    throw new InvalidDataException($"{source}: un'iscrizione squadra contiene un riferimento persona non valido.");
            }
            else if ((entry.EntryType == "PLAYER" || entry.EntryType == "OFFICIAL") &&
                     !string.IsNullOrWhiteSpace(entry.PersonId) && personIds.Contains(entry.PersonId))
            {
                var person = database.People.First(x => x.Id == entry.PersonId);
                if (person.PersonType != entry.EntryType)
                    throw new InvalidDataException($"{source}: il tipo di una persona non corrisponde alla relativa iscrizione.");
            }
            else
                throw new InvalidDataException($"{source}: un'associazione atleta/dirigente richiama una persona inesistente o ha un tipo non valido.");
        }
    }

    private static void ValidateIds(IEnumerable<string> ids, string collectionName, string source)
    {
        var values = ids.ToList();
        if (values.Any(string.IsNullOrWhiteSpace) ||
            values.Distinct(StringComparer.Ordinal).Count() != values.Count)
            throw new InvalidDataException($"{source}: gli identificativi di {collectionName} sono mancanti o duplicati. I dati esistenti non sono stati modificati.");
    }

    private void UpgradeSchema()
    {
        if (Data.SchemaVersion < 2)
        {
            // In schema 1 IsSelected existed but was not used by the application;
            // its default value must not make every athlete appear already called up.
            foreach (var entry in Data.TeamEntries.Where(x => x.EntryType != "TEAM"))
                entry.IsSelected = false;
            Data.SchemaVersion = 2;
        }
    }

    public async Task SaveAsync()
    {
        // Non consentire mai un salvataggio partendo da un archivio non caricato
        // o da una lettura fallita: eviterebbe che lo stato iniziale vuoto
        // sovrascriva un archivio locale esistente.
        if (!IsLoaded || !string.IsNullOrWhiteSpace(LoadError))
            throw new InvalidOperationException("Archivio non caricato: salvataggio bloccato per proteggere i dati esistenti.");

        var json = JsonSerializer.Serialize(Data, JsonOptions);
        await js.InvokeVoidAsync("archiveStorage.set", StorageKey, json);
        Changed?.Invoke();
    }


    public async Task<string> ExportJsonAsync()
    {
        return JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true });
    }

    public async Task<string> CreateBackupAsync()
    {
        var json = await ExportJsonAsync();
        await js.InvokeVoidAsync("archiveStorage.set", BackupKey, json);
        return json;
    }

    public async Task ReplaceFromJsonAsync(string json)
    {
        var imported = JsonSerializer.Deserialize<ArchiveDatabase>(json, JsonOptions)
            ?? throw new InvalidOperationException("Il file JSON non contiene un archivio valido.");
        ValidateCollections(imported, "Il file JSON selezionato");
        if (imported.SchemaVersion < 2)
        {
            foreach (var entry in imported.TeamEntries.Where(x => x.EntryType != "TEAM")) entry.IsSelected = false;
            imported.SchemaVersion = 2;
        }
        if (imported.Championships.Count == 0 && imported.Teams.Count == 0 && imported.People.Count == 0)
            throw new InvalidOperationException("L'archivio selezionato è vuoto. L'archivio attuale non è stato modificato.");

        // Se l'archivio corrente non è stato caricato, non sovrascrivere
        // il backup esistente con lo stato vuoto/iniziale: può essere l'unica
        // copia recuperabile dei dati precedenti.
        if (IsLoaded && string.IsNullOrWhiteSpace(LoadError))
            await CreateBackupAsync();
        Data = imported;
        IsLoaded = true;
        LoadError = null;
        await SaveAsync();
    }

    public async Task<bool> RestoreBackupAsync()
    {
        var json = await js.InvokeAsync<string?>("archiveStorage.get", BackupKey);
        if (string.IsNullOrWhiteSpace(json)) return false;

        var restored = JsonSerializer.Deserialize<ArchiveDatabase>(json, JsonOptions);
        if (restored is null)
            throw new InvalidDataException("La copia di sicurezza non contiene un archivio valido.");

        ValidateCollections(restored, "La copia di sicurezza");
        if (restored.Championships.Count == 0 && restored.Teams.Count == 0 && restored.People.Count == 0)
            throw new InvalidDataException("La copia di sicurezza risulta vuota. L'archivio corrente non è stato modificato.");

        // Conserva una copia dello stato corrente prima del ripristino,
        // quando lo stato corrente è stato caricato correttamente.
        if (IsLoaded && string.IsNullOrWhiteSpace(LoadError))
            await CreateBackupAsync();

        Data = restored;
        UpgradeSchema();
        IsLoaded = true;
        LoadError = null;
        await SaveAsync();
        return true;
    }

    public async Task<bool> HasBackupAsync()
    {
        var json = await js.InvokeAsync<string?>("archiveStorage.get", BackupKey);
        return !string.IsNullOrWhiteSpace(json);
    }

    public async Task ImportWorkbookAsync(ArchiveWorkbookImport import)
    {
        if (!IsLoaded || !string.IsNullOrWhiteSpace(LoadError))
            throw new InvalidOperationException("Importazione bloccata: l'archivio non è stato caricato correttamente.");

        // La stagione deve provenire dal foglio Gara del modello Excel: non assegnare
        // mai una stagione fissa, perché importerebbe le rose nell'anno sbagliato.
        if (string.IsNullOrWhiteSpace(import.Season))
            throw new InvalidOperationException("Nel foglio Gara del file Excel non è stata trovata la stagione sportiva. Completa il campo stagione e ripeti l'importazione.");

        var seasonName = import.Season.Trim();
        var season = Data.Seasons.FirstOrDefault(x => Same(x.Name, seasonName));
        if (season is null)
        {
            season = new ArchiveSeason { Name = seasonName };
            Data.Seasons.Add(season);
        }

        foreach (var categoryName in import.Championships.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            GetOrAddChampionship(categoryName);

        foreach (var teamRow in import.Teams)
        {
            if (string.IsNullOrWhiteSpace(teamRow.Championship) || string.IsNullOrWhiteSpace(teamRow.Team)) continue;
            var championship = GetOrAddChampionship(teamRow.Championship);
            var team = Data.Teams.FirstOrDefault(x => Same(x.Name, teamRow.Team));
            if (team is null)
            {
                team = new ArchiveTeam { Name = teamRow.Team.Trim() };
                Data.Teams.Add(team);
            }
            if (!Data.TeamEntries.Any(x => x.TeamId == team.Id && x.ChampionshipId == championship.Id &&
                    x.SeasonId == season.Id && x.EntryType == "TEAM" && x.IsActive))
                Data.TeamEntries.Add(new ArchiveTeamEntry { TeamId = team.Id, ChampionshipId = championship.Id, SeasonId = season.Id, EntryType = "TEAM" });
        }

        foreach (var personRow in import.People)
        {
            if (string.IsNullOrWhiteSpace(personRow.Championship) || string.IsNullOrWhiteSpace(personRow.Team) || string.IsNullOrWhiteSpace(personRow.Name)) continue;
            var championship = GetOrAddChampionship(personRow.Championship);
            var team = Data.Teams.FirstOrDefault(x => Same(x.Name, personRow.Team));
            if (team is null)
            {
                team = new ArchiveTeam { Name = personRow.Team.Trim() };
                Data.Teams.Add(team);
            }
            if (!Data.TeamEntries.Any(x => x.TeamId == team.Id && x.ChampionshipId == championship.Id &&
                    x.SeasonId == season.Id && x.EntryType == "TEAM" && x.IsActive))
                Data.TeamEntries.Add(new ArchiveTeamEntry { TeamId = team.Id, ChampionshipId = championship.Id, SeasonId = season.Id, EntryType = "TEAM" });

            var rawNumber = (personRow.Number ?? "").Trim();
            var isOfficial = rawNumber.Length == 1 && "ABCDE".Contains(rawNumber.ToUpperInvariant());
            var personType = isOfficial ? "OFFICIAL" : "PLAYER";
            var person = Data.People.FirstOrDefault(x => Same(x.FullName, personRow.Name) && x.PersonType == personType);
            if (person is null)
            {
                person = new ArchivePerson { FullName = personRow.Name.Trim(), PersonType = personType };
                Data.People.Add(person);
            }

            var number = isOfficial ? "" : rawNumber;
            var letter = isOfficial ? rawNumber.ToUpperInvariant() : "";
            var entry = Data.TeamEntries.FirstOrDefault(x => x.TeamId == team.Id && x.ChampionshipId == championship.Id &&
                x.SeasonId == season.Id && x.PersonId == person.Id && x.EntryType == personType && x.IsActive);
            if (entry is null)
                Data.TeamEntries.Add(new ArchiveTeamEntry { TeamId = team.Id, ChampionshipId = championship.Id, SeasonId = season.Id,
                    PersonId = person.Id, EntryType = personType, ShirtNumber = number, OfficialLetter = letter });
            else
            {
                entry.ShirtNumber = number;
                entry.OfficialLetter = letter;
            }
        }
        await SaveAsync();
    }

    public ArchiveChampionship GetOrAddChampionship(string name)
    {
        // Il modello Excel usa "Giovanile"; nell'archivio manteniamo la denominazione estesa concordata.
        if (Same(name, "Giovanile")) name = "Serie Giovanile";
        var found = Data.Championships.FirstOrDefault(x => Same(x.Name, name));
        if (found is not null) return found;
        var item = new ArchiveChampionship { Name = name.Trim() };
        Data.Championships.Add(item);
        return item;
    }

    public static bool Same(string? a, string? b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed class ArchiveWorkbookImport
{
    public string Season { get; set; } = "";
    public List<string> Championships { get; set; } = [];
    public List<ArchiveWorkbookTeam> Teams { get; set; } = [];
    public List<ArchiveWorkbookPerson> People { get; set; } = [];
}
public sealed class ArchiveWorkbookTeam { public string Championship { get; set; } = ""; public string Team { get; set; } = ""; }
public sealed class ArchiveWorkbookPerson { public string Championship { get; set; } = ""; public string Team { get; set; } = ""; public string Name { get; set; } = ""; public string Number { get; set; } = ""; }
