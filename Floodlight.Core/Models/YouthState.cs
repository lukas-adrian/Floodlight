namespace Floodlight.Core.Models;

/// <summary>Position the scouts look for.</summary>
public enum YouthFocus { Balanced, Goalkeepers, Defenders, Midfielders, Strikers }

/// <summary>Junior between 15 and 18. He becomes a real player with his first contract.</summary>
public class YouthPlayer
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public DateTime DateOfBirth { get; set; }
    public int? NationalityId { get; set; }
    public Position Position { get; set; }
    public StrongFoot StrongFoot { get; set; }
    public HairColor HairColor { get; set; }
    public HairStyle HairStyle { get; set; }
    // Exact value, it grows a little every week
    public double Skill { get; set; }
    // 0 (none) to 4 (mega talent)
    public int Talent { get; set; }
    // Highest full strength the news have told about. 0 = not known yet
    public int ToldSkill { get; set; }

    public int GetAge(DateTime today) =>
        today.Year - DateOfBirth.Year - (DateOfBirth.AddYears(today.Year - DateOfBirth.Year) > today ? 1 : 0);
}

/// <summary>Juniors and second team of the managed club. Stored as JSON.</summary>
public class YouthState
{
    // The managed club
    public int TeamId { get; set; }
    // 1 to 5
    public int Level { get; set; } = 1;
    // The next level is open from this day on
    public DateTime? UpgradeUntil { get; set; }
    public YouthFocus Focus { get; set; }
    public List<YouthPlayer> Players { get; set; } = new();
    public int NextId { get; set; } = 1;
    public DateTime LastDay { get; set; }
    // The latest first
    public List<TransferNews> News { get; set; } = new();

    // Founded by the player, not in reserve_teams.json
    public int? FoundedTeamId { get; set; }
    // The second team starts next summer
    public bool IsFounding { get; set; }
}

public class YouthStateRecord
{
    public int Id { get; set; }
    public string Json { get; set; } = "";
}
