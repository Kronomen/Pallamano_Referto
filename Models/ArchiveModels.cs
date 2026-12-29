namespace RefertoPallamano_Blazor.Models;

public sealed class ArchiveDatabase
{
    public int SchemaVersion { get; set; } = 2;
    public List<ArchiveChampionship> Championships { get; set; } = [];
    public List<ArchiveSeason> Seasons { get; set; } = [];
    public List<ArchiveTeam> Teams { get; set; } = [];
    public List<ArchivePerson> People { get; set; } = [];
    public List<ArchiveTeamEntry> TeamEntries { get; set; } = [];
}

public sealed class ArchiveChampionship
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Gender { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class ArchiveSeason
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    private static DateOnly DefaultSeasonStart => DateOnly.FromDateTime(DateTime.Today).Month >= 7
        ? new DateOnly(DateTime.Today.Year, 7, 1)
        : new DateOnly(DateTime.Today.Year - 1, 7, 1);
    public DateOnly StartDate { get; set; } = DefaultSeasonStart;
    public DateOnly EndDate { get; set; } = DefaultSeasonStart.AddYears(1).AddDays(-1);
    public bool IsActive { get; set; } = true;
}

public sealed class ArchiveTeam
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class ArchivePerson
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FullName { get; set; } = "";
    public string PersonType { get; set; } = "PLAYER";
    public bool IsActive { get; set; } = true;
}

// Associa una persona a una squadra, a un campionato e a una stagione.
// Numero e lettera sono attributi dell'iscrizione, non dell'anagrafica personale.
public sealed class ArchiveTeamEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string TeamId { get; set; } = "";
    public string ChampionshipId { get; set; } = "";
    public string SeasonId { get; set; } = "";
    public string PersonId { get; set; } = "";
    public string EntryType { get; set; } = "PLAYER";
    public string ShirtNumber { get; set; } = "";
    public string OfficialLetter { get; set; } = "";
    public bool IsSelected { get; set; } = false;
    public bool IsActive { get; set; } = true;
}
