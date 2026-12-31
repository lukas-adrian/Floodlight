using LeagueRulesModel = Floodlight.Core.Models.LeagueRules;

namespace Floodlight.Core.Services.World;

/// <summary>Dates of a season, calculated from the rules of the league.</summary>
public static class SeasonCalendar
{
    // Midweek matches are played on Wednesday if the match day is Saturday
    private const int DaysToMidweek = 4;

    /// <summary>The n-th weekday of a month, for example the third Saturday in August.</summary>
    public static DateTime GetNthDayOfMonth(int year, int month, int n, DayOfWeek dayOfWeek)
    {
        if (month < 1 || month > 12) return new DateTime(year, 1, 1);

        var first = new DateTime(year, month, 1);
        int offset = ((int)dayOfWeek - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + (n - 1) * 7);
    }

    /// <summary>First and last day of the season. year = year of the start.</summary>
    public static (DateTime Start, DateTime End) GetSeason(LeagueRulesModel rules, int year) =>
        (GetNthDayOfMonth(year, rules.StartMonth, rules.StartWeekOfMonth, rules.MatchDay),
         GetNthDayOfMonth(year + 1, rules.EndMonth, rules.EndWeekOfMonth, rules.MatchDay));

    /// <summary>First and last day of the winter break. Without one (month 0) no day is between both.</summary>
    public static (DateTime Start, DateTime End) GetWinterBreak(LeagueRulesModel rules, int year) =>
        rules.WinterBreakStartMonth == 0 ? (DateTime.MaxValue, DateTime.MinValue) :
        (GetNthDayOfMonth(year, rules.WinterBreakStartMonth, rules.WinterBreakStartWeek, DayOfWeek.Monday),
         GetNthDayOfMonth(year + 1, rules.WinterBreakEndMonth, rules.WinterBreakEndWeek, DayOfWeek.Sunday));

    /// <summary>
    /// One date per matchday. Weekends come first, only leagues with more matchdays than weekends
    /// also play during the week, spread over the whole season. blocked = dates of the cups.
    /// </summary>
    public static List<DateTime> GetMatchDates(LeagueRulesModel rules, int year, int count,
        IReadOnlySet<DateTime>? blocked = null)
    {
        var (start, end) = GetSeason(rules, year);
        var (breakStart, breakEnd) = GetWinterBreak(rules, year);
        bool IsFree(DateTime date) => date >= breakStart && date <= breakEnd || blocked?.Contains(date) == true;

        var weekends = new List<DateTime>();
        for (var date = start; date <= end; date = date.AddDays(7))
        {
            if (!IsFree(date)) weekends.Add(date);
        }
        if (weekends.Count >= count) return weekends.Take(count).ToList();

        // No match in the week after the last weekend, the season is over then
        var midweeks = weekends.SkipLast(1).Select(d => d.AddDays(DaysToMidweek)).Where(d => !IsFree(d)).ToList();
        int missing = count - weekends.Count;
        if (missing > midweeks.Count)
            throw new InvalidOperationException($"{rules.Name}: {count} matchdays do not fit into the season.");

        var extra = Enumerable.Range(0, missing).Select(i => midweeks[(int)((i + 0.5) * midweeks.Count / missing)]);
        return weekends.Concat(extra).Order().ToList();
    }
}
