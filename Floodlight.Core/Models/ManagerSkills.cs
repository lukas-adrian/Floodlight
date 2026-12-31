namespace Floodlight.Core.Models;

// Integration = young players. The name is stored in the saves
public enum ManagerSkill { Negotiation, Motivation, Training, Authority, Languages, Charisma, Integration }

public enum ManagerStart { Beginner, Experienced, Star }

/// <summary>What the manager can do, 0 to 15. The usual level changes nothing. Stored as a part of ManagerCareer.</summary>
public class ManagerSkills
{
    public const double MaxLevel = 15;
    public const double UsualLevel = 6;
    // For the free choice at the start of a game
    public const int MaxStartLevel = 12;
    private const double YearsFactor = 0.012;
    private const int CourseDays = 56;

    public static readonly ManagerSkill[] All = Enum.GetValues<ManagerSkill>();

    // With the part of the next level
    public Dictionary<ManagerSkill, double> Levels { get; set; } = new();
    // Learns twice as fast
    public ManagerSkill? Focus { get; set; }
    public ManagerSkill? Course { get; set; }
    public DateTime? CourseUntil { get; set; }
    // Year in which the season of the last course has started
    public int CourseSeason { get; set; }

    public static int GetStartLevel(ManagerStart start) => start switch { ManagerStart.Beginner => 3, ManagerStart.Star => 10, _ => (int)UsualLevel };

    public double Get(ManagerSkill skill) => Levels.GetValueOrDefault(skill, UsualLevel);
    public int GetLevel(ManagerSkill skill) => (int)Get(skill);

    /// <summary>0 = usual manager, 1 = the best one, below 0 = beginner.</summary>
    public double GetEffect(ManagerSkill skill) => (GetLevel(skill) - UsualLevel) / (MaxLevel - UsualLevel);

    /// <summary>A week at work. The better he is, the slower it goes. Returns the skill of a finished course.</summary>
    public ManagerSkill? Learn(DateTime today, bool isWorking)
    {
        if (isWorking)
            foreach (var skill in All)
                Levels[skill] = Math.Min(MaxLevel, Get(skill) + YearsFactor * (MaxLevel - Get(skill)) / (MaxLevel - UsualLevel) * (skill == Focus ? 2 : 1));
        if (Course is not { } course || CourseUntil > today) return null;
        Levels[course] = Math.Min(MaxLevel, Get(course) + 1);
        (Course, CourseUntil) = (null, null);
        return course;
    }

    public long GetCoursePrice(ManagerSkill skill) => (long)Math.Pow(GetLevel(skill) + 1, 2) * 400;

    public void StartCourse(ManagerSkill skill, DateTime today, int season) => (Course, CourseUntil, CourseSeason) = (skill, today.AddDays(CourseDays), season);
}
