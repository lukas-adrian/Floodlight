using System.Text.Json;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>A manager who had to go.</summary>
public record Dismissal(Team Team, DateTime Date, double Trust);

/// <summary>
/// Trust of all boards in their managers, the same rules for computer clubs and the managed team.
/// Call RunWeek once a week, StartSeason and EndSeason around it.
/// </summary>
public class BoardRoom
{
    public const double DismissalTrust = 50;
    private const double StartTrust = 72;
    private const double UsualTrust = 75;
    // Every manager gets some time
    private const int ProtectedDays = 56;
    // Trust per point more or less than expected
    private const double PointValue = 1.2;
    // Points per match for every point of strength above the average of the league
    private const double StrengthValue = 0.25;
    private const double UsualPoints = 1.37;
    // The table says little before
    private const int MatchesBeforeTable = 6;
    private const double PlaceValue = 0.12;
    private const double DebtValue = 0.4;
    // Old success and old failure are forgotten, part per match
    private const double TrustFade = 0.03;
    // Chance per season for somebody new at the top
    private const double NewPresident = 0.03;

    private readonly GameWorld _gameWorld;
    private readonly Random _random;
    private readonly Dictionary<string, NameList> _names;

    private Dictionary<int, ClubBoard> Boards => _gameWorld.TransferState.Boards;

    public BoardRoom(GameWorld gameWorld, Dictionary<string, NameList> names, Random random)
    {
        _gameWorld = gameWorld;
        _names = names;
        _random = random;
    }

    // --- Start ---

    private class BoardStart
    {
        public double Board { get; set; } = 3;
    }

    /// <summary>Calm of the boards by club. Without a readable file all of them are normal.</summary>
    private static Dictionary<int, BoardStart> LoadStarts()
    {
        try
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };
            return JsonSerializer.Deserialize<Dictionary<int, BoardStart>>(File.ReadAllText(PathService.ClubBoardsPath), options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"club_boards.json: {ex.Message}");
            return new();
        }
    }

    /// <summary>Calm of the board in a new game.</summary>
    public static double GetStartCalm(Team team) => Math.Clamp(team.Setup?.Board ?? LoadStarts().GetValueOrDefault(team.Id)?.Board ?? 3, 0, 5);

    public ClubBoard Get(Team team)
    {
        if (!Boards.ContainsKey(team.Id)) AddMissing();
        return Boards[team.Id];
    }

    private void AddMissing()
    {
        var starts = LoadStarts();
        foreach (var team in _gameWorld.Leagues.Values.SelectMany(l => l.Teams).Where(t => !Boards.ContainsKey(t.Id)))
        {
            double calm = Math.Clamp(team.Setup?.Board ?? (starts.TryGetValue(team.Id, out var start) ? start.Board : 3), 0, 5);
            Boards[team.Id] = new ClubBoard
            {
                Calm = calm, UsualCalm = calm, President = CreateName(team), Trust = StartTrust + _random.Next(-6, 7),
                // Nobody knows how long the others are already there
                ManagerSince = _gameWorld.CurrentDate.Date.AddDays(-_random.Next(60, 1500))
            };
        }
    }

    private string CreateName(Team team)
    {
        var names = _names.GetValueOrDefault(team.League?.Country?.Code ?? "") ?? _names.Values.First();
        return $"{names.FirstNames[_random.Next(names.FirstNames.Length)]} {names.LastNames[_random.Next(names.LastNames.Length)]}";
    }

    /// <summary>Goals of all boards. Call this when the squads for the new season are complete.</summary>
    public void StartSeason()
    {
        AddMissing();
        foreach (var league in _gameWorld.Leagues.Values)
        {
            var order = league.Teams.OrderByDescending(PlayerMarket.GetStrength).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                var board = Boards[order[i].Id];
                board.RealisticPlace = i + 1;
                // A nervous board always wants more than the squad can give
                board.GoalPlace = Math.Clamp((int)Math.Round(i + 1 - (3.5 - board.Calm) * order.Count / 36.0), 1, order.Count);
                // A save from before the boards can start in the middle of a season
                var entry = league.Table.Entries.FirstOrDefault(e => e.Team.Id == order[i].Id);
                (board.JudgedMatches, board.JudgedPoints, board.Dismissals) = (entry?.Played ?? 0, entry?.Points ?? 0, 0);
            }
        }
    }

    // --- Week ---

    /// <summary>Losses hurt more with a nervous board.</summary>
    public static double GetNerves(ClubBoard board) => 1.65 - board.Calm * 0.2;

    /// <summary>Judges the matches since the last time. Returns the managers who have to go.</summary>
    public List<Dismissal> RunWeek(DateTime today)
    {
        AddMissing();
        var dismissals = new List<Dismissal>();
        foreach (var league in _gameWorld.Leagues.Values)
        {
            var strengths = league.Teams.ToDictionary(t => t.Id, PlayerMarket.GetStrength);
            double average = strengths.Values.Average();
            var table = league.Table.GetSortedEntries();
            for (int i = 0; i < table.Count; i++)
            {
                var entry = table[i];
                var board = Boards[entry.Team.Id];
                int matches = entry.Played - board.JudgedMatches, points = entry.EarnedPoints - board.JudgedPoints;
                (board.JudgedMatches, board.JudgedPoints) = (entry.Played, entry.EarnedPoints);
                if (matches <= 0) continue;

                double expected = Math.Clamp(UsualPoints + (strengths[entry.Team.Id] - average) * StrengthValue, 0.4, 2.5);
                double change = (points - matches * expected) * PointValue;
                if (entry.Played >= MatchesBeforeTable)
                    change += (board.GoalPlace - (i + 1)) * 18.0 / table.Count * PlaceValue * matches;
                change += entry.Team.GroundsTrust * matches;
                if (entry.Team.TransferBudgetEur < 0) change -= DebtValue * matches;
                // Not more than half at once, a whole season can be simulated in one go
                change += (UsualTrust - board.Trust) * Math.Min(0.5, TrustFade * matches);
                Judge(entry.Team, board, change, today);

                if (board.Trust < DismissalTrust && (today - board.ManagerSince).TotalDays >= ProtectedDays && board.VacantUntil == null)
                    dismissals.Add(new Dismissal(entry.Team, today, board.Trust));
            }
        }
        return dismissals;
    }

    /// <summary>Changes the trust. Bad news count less with many injured players and after a long time together.</summary>
    public void Judge(Team team, ClubBoard board, double change, DateTime today)
    {
        if (change < 0)
        {
            double years = Math.Clamp((today - board.ManagerSince).TotalDays / 365, 0, 10);
            change *= GetNerves(board) / (1 + years * 0.06);
            if (team.Players.Count(p => p.InjuryDaysRemaining > 0) >= 5) change *= 0.7;
        }
        board.Trust = Math.Round(Math.Clamp(board.Trust + change, 0, 100), 2);
    }

    /// <summary>The post is free until a new manager has been found.</summary>
    public void Dismiss(Team team, DateTime today)
    {
        var board = Get(team);
        board.Dismissals++;
        board.VacantUntil = today.AddDays(_random.Next(14, 36));
    }

    /// <summary>A computer manager takes over every post that has been free long enough.</summary>
    public List<Team> FillPosts(DateTime today)
    {
        var teams = _gameWorld.Leagues.Values.SelectMany(l => l.Teams).Where(t => Boards.GetValueOrDefault(t.Id)?.VacantUntil <= today).ToList();
        foreach (var team in teams) Appoint(team, today);
        return teams;
    }

    public void Appoint(Team team, DateTime today)
    {
        var board = Get(team);
        (board.VacantUntil, board.ManagerSince, board.Trust) = (null, today, StartTrust + _random.Next(-5, 6));
    }

    // --- End of the season ---

    /// <summary>
    /// Goal, titles and relegation. Call this before the teams change their leagues. Returns the managers who have to go.
    /// </summary>
    public List<Dismissal> EndSeason(WorldSeason season, IReadOnlyCollection<LeagueMove> moves, DateTime today)
    {
        AddMissing();
        var dismissals = new List<Dismissal>();
        foreach (var league in season.Leagues.Select(l => l.League))
        {
            var table = league.Table.GetSortedEntries();
            for (int i = 0; i < table.Count; i++)
            {
                var team = table[i].Team;
                var board = Boards[team.Id];
                if (board.GoalPlace == 0) continue;
                double places = (board.GoalPlace - (i + 1)) * 18.0 / table.Count;
                bool isUp = moves.Any(m => m.IsPromotion && m.Team.Id == team.Id), isDown = moves.Any(m => !m.IsPromotion && m.Team.Id == team.Id);
                int cups = season.Cups.Count(c => c.WinnerId == team.Id && !c.IsSupercup);

                double change = places >= 0 ? Math.Min(7, 1 + places) : Math.Max(-12, places * 1.2);
                if (i == 0) change += 6;
                if (isUp) change += 6;
                if (isDown) change -= 10;
                bool wasVacant = board.VacantUntil != null;
                Judge(team, board, change + cups * 4, today);

                // The board itself: success and patience make it calm
                double calm = places >= 3 || i == 0 || cups > 0 || isUp ? 0.15 : places <= -4 ? -0.12 : 0;
                if (isDown) calm -= 0.2;
                if (team.TransferBudgetEur < 0) calm -= 0.1;
                calm -= board.Dismissals * 0.1;
                if ((today - board.ManagerSince).TotalDays > 3 * 365) calm += 0.08;
                calm += (board.UsualCalm - board.Calm) * 0.1;
                if (_random.NextDouble() < NewPresident)
                {
                    board.President = CreateName(team);
                    calm += (_random.NextDouble() - 0.5) * 3;
                }
                board.Calm = Math.Round(Math.Clamp(board.Calm + calm, 0, 5), 2);
                if (!wasVacant && board.Trust < DismissalTrust && (today - board.ManagerSince).TotalDays >= ProtectedDays)
                    dismissals.Add(new Dismissal(team, today, board.Trust));
            }
        }
        return dismissals;
    }
}
