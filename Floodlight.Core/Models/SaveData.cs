namespace Floodlight.Core.Models;

public class SaveData
{
    public DateTime CurrentDate { get; set; }
    public Dictionary<int, PlayerSaveData> Players { get; set; } = new();
    public Dictionary<int, TeamSaveData> Teams { get; set; } = new();
    public LeagueTableSaveData LeagueTable { get; set; } = new();
}

public class PlayerSaveData
{
    public double Form { get; set; }
    public double Motivation { get; set; }
    public double Condition { get; set; }
    public double Freshness { get; set; }
    public int InjuryDaysRemaining { get; set; }
    public long WageEur { get; set; }
    public int ContractValidUntil { get; set; }
    public int? TeamId { get; set; }
}

public class TeamSaveData
{
    public long TransferBudgetEur { get; set; }
    public long ClubWorthEur { get; set; }
}

public class LeagueTableSaveData
{
    public List<LeagueTableEntrySaveData> Entries { get; set; } = new();
}

public class LeagueTableEntrySaveData
{
    public int TeamId { get; set; }
    public int Played { get; set; }
    public int Won { get; set; }
    public int Drawn { get; set; }
    public int Lost { get; set; }
    public int GoalsFor { get; set; }
    public int GoalsAgainst { get; set; }
}