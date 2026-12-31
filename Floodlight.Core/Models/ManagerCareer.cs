namespace Floodlight.Core.Models;

/// <summary>Contract of the manager. All amounts go to the manager, the club pays them from its operation costs.</summary>
public class ManagerContract
{
    public long Salary { get; set; }
    public long PointBonus { get; set; }
    public long TitleBonus { get; set; }
    public long GoalBonus { get; set; }
    public DateTime Until { get; set; }
    // Allows a change to another club at any time
    public bool HasReleaseClause { get; set; }
}

public enum DepartureReason { None, Dismissed, Resigned, ContractEnded, OtherClub }

/// <summary>Time at one club.</summary>
public class CareerStation
{
    public int TeamId { get; set; }
    public string TeamName { get; set; } = "";
    public DateTime From { get; set; }
    public DateTime? To { get; set; }
    public DepartureReason Reason { get; set; }
    public int Won { get; set; }
    public int Drawn { get; set; }
    public int Lost { get; set; }
    // Championships and cups
    public int Titles { get; set; }
    public int Promotions { get; set; }
    public int Relegations { get; set; }
}

/// <summary>Another club wants the manager.</summary>
public class JobOffer
{
    public int TeamId { get; set; }
    public ManagerContract Contract { get; set; } = new();
    public DateTime ValidUntil { get; set; }
    // The present club has agreed to let him go
    public bool IsReleased { get; set; }
    // The manager has already talked about the money, there is no second time
    public bool HasTalked { get; set; }
}

/// <summary>What the manager has earned in a season, named after the year of its start.</summary>
public class IncomeYear
{
    public int Season { get; set; }
    public List<string> Clubs { get; set; } = new();
    public long Salary { get; set; }
    public long Bonus { get; set; }
    public long Severance { get; set; }
    public long Total => Salary + Bonus + Severance;
}

public record TrustPoint(DateTime Date, double Trust);

/// <summary>The person behind the desk, stays the same at every club. Stored as a part of TransferState.</summary>
public class ManagerCareer
{
    // null = without a club
    public ManagerContract? Contract { get; set; }
    public bool HasClub => Contract != null;
    public long Money { get; set; }
    public ManagerSkills Skills { get; set; } = new();
    // File name in Data/Images/Manager without ending, null = none chosen
    public string? Picture { get; set; }
    // null in games that were started before it was asked
    public DateTime? BirthDate { get; set; }

    /// <summary>Born on February 29th = celebrates on the 28th in the other years.</summary>
    public bool IsBirthday(DateTime day) => BirthDate is { } born && born.Year < day.Year
        && day.Date == new DateTime(day.Year, born.Month, Math.Min(born.Day, DateTime.DaysInMonth(day.Year, born.Month)));

    public ManagerImage Image { get; set; } = new();
    // Id in private_life.json and what the manager has of it
    public Dictionary<string, Holding> Holdings { get; set; } = new();
    public long Donated { get; set; }
    public DateTime? LastDonation { get; set; }
    public PrivateLife Private { get; set; } = new();
    // On the scale of the strength of the clubs: who would hire this manager
    public double Fame { get; set; }

    public List<IncomeYear> Income { get; set; } = new();
    public List<CareerStation> Stations { get; set; } = new();
    public List<JobOffer> Offers { get; set; } = new();
    // Team id and day of the refusal
    public Dictionary<int, DateTime> Refusals { get; set; } = new();
    public List<TrustPoint> History { get; set; } = new();

    // Shown once on the next screen, also after a change of the club
    public List<string> Notes { get; set; } = new();

    // The salary is paid up to this day
    public DateTime? PaidUntil { get; set; }
    public DateTime? LastTalk { get; set; }
    public DateTime? LastExtension { get; set; }
    // Season in which the goal has been discussed for the last time
    public int GoalTalks { get; set; }

    /// <summary>The year of the season in which the money is earned.</summary>
    public IncomeYear GetIncome(int season)
    {
        var income = Income.Find(i => i.Season == season);
        if (income == null) Income.Add(income = new IncomeYear { Season = season });
        if (Station is { } station && !income.Clubs.Contains(station.TeamName)) income.Clubs.Add(station.TeamName);
        return income;
    }

    public CareerStation? Station => Stations.LastOrDefault(s => s.To == null);
}
