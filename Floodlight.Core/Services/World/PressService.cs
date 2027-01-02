using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>
/// What the newspapers write about the managed team: farewells, anniversaries and gossip.
/// Nothing of it has an effect on the game.
/// </summary>
public class PressService
{
    private const int MaxShown = 40;
    // An older transfer is no news any more
    private const int MaxDaysAfterTransfer = 14;
    private const int LegendYears = 6;
    private const int LegendMatches = 150;
    private static readonly int[] YearMarks = [5, 10, 15, 20];
    private static readonly int[] MatchMarks = [100, 200, 300, 400, 500];
    private static readonly int[] GoalMarks = [50, 100, 150, 200];

    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _season;
    private readonly Team _team;
    private readonly StaffManager _staff;
    private readonly BoardRoom _boards;
    private readonly Random _random;
    private readonly List<PressText> _texts;
    private readonly Func<List<(int Year, int PlayerId, int Matches, int Goals)>> _readSeasons;
    // First year at the club. The staff office forgets who has left, here they are still needed
    private readonly Dictionary<int, int> _since = new();
    private Dictionary<int, PressCount>? _past;
    private int _firstYear;

    /// <summary>readSeasons = everybody who played for the club in the finished league seasons.</summary>
    public PressService(GameWorld gameWorld, WorldSeason season, Team team, StaffManager staff, BoardRoom boards, string textPath,
        Func<List<(int Year, int PlayerId, int Matches, int Goals)>> readSeasons, Random random)
    {
        (_gameWorld, _season, _team, _staff, _boards, _random) = (gameWorld, season, team, staff, boards, random);
        _readSeasons = readSeasons;
        _texts = PressText.Load(textPath);
        Remember();
    }

    private PressState State => _gameWorld.TransferState.Press;

    /// <summary>Big clubs in high divisions and nervous boards are in the newspaper every day.</summary>
    public static PressHeat GetHeat(Team team, ClubBoard board)
    {
        // 300 visitors = nobody cares, 50.000 = everybody does
        double size = Math.Clamp(Math.Log(Math.Max(1, FanBase.GetVisitors(team)) / 300) / Math.Log(50_000 / 300.0), 0, 1);
        double heat = size * 0.75 + (1 - Math.Clamp(board.Calm, 0, 5) / 5) * 0.25;
        return heat < 0.5 ? PressHeat.Quiet : heat < 0.79 ? PressHeat.Normal : PressHeat.SharkPool;
    }

    public PressHeat Heat => GetHeat(_team, _boards.Get(_team));

    /// <summary>Articles of this day. result = "won", "lost" or "draw" on the day after a match, otherwise empty.</summary>
    public List<PressStory> RunDay(DateTime today, string result, bool isMatchDay)
    {
        Remember();
        var stories = new List<PressStory>();
        foreach (var transfer in _gameWorld.Transfers.Where(t => t.From?.Id == _team.Id && t.Kind == TransferKind.Sale && t.To.FirstTeamId != _team.Id
                     && (today - t.Date).TotalDays is >= 0 and <= MaxDaysAfterTransfer).ToList())
            if (WriteFarewell(transfer.Player, transfer.To, transfer.Fee, transfer.Date, today) is { } farewell) stories.Add(farewell);
        foreach (int id in State.Departed.Where(d => (today - d.Value).TotalDays > 60).Select(d => d.Key).ToList()) State.Departed.Remove(id);

        stories.AddRange(WriteAnniversaries(today));
        if (!isMatchDay && WriteGossip(today, result) is { } gossip) stories.Add(gossip);
        return stories;
    }

    /// <summary>Contracts that end in the summer. Call Count before the tables start again from zero.</summary>
    public List<PressStory> EndSeason(List<Player> left, Dictionary<int, PressCount> counts, DateTime today) =>
        left.Select(p => WriteFarewell(p, p.TeamId is { } id && id != _team.Id ? _gameWorld.Teams.GetValueOrDefault(id) : null, 0, today, today, counts.GetValueOrDefault(p.Id)))
            .OfType<PressStory>().ToList();

    public Dictionary<int, PressCount> Count() => _team.Players.ToDictionary(p => p.Id, Count);

    /// <summary>Gossip does not repeat itself soon. After the match there is most to write.</summary>
    private PressStory? WriteGossip(DateTime today, string result)
    {
        var heat = Heat;
        double chance = heat switch { PressHeat.Quiet => 0.1, PressHeat.Normal => 0.2, _ => 0.4 };
        // On the other days there is much less
        if (result == "") chance *= 0.08;
        if (_random.NextDouble() >= chance) return null;
        string level = heat switch { PressHeat.Quiet => "quiet", PressHeat.Normal => "normal", _ => "shark" };
        var fitting = _texts.Where(t => t.Kind == "gossip" && (t.Heat == "" || t.Heat == level) && (t.After == "" || t.After == result)).ToList();
        // The result is more interesting than anything else
        if (fitting.Any(t => t.After != "") && _random.NextDouble() < 0.5) fitting.RemoveAll(t => t.After == "");
        if (Pick(fitting) is not { } text) return null;
        var player = _team.Players.Count > 0 ? _team.Players[_random.Next(_team.Players.Count)] : null;
        return new PressStory { Date = today, Text = Fill(text.GetText(), player, 0, new PressCount(0, 0), null) };
    }

    private IEnumerable<PressStory> WriteAnniversaries(DateTime today)
    {
        foreach (var player in _team.Players.Where(p => !p.Terms.IsOnLoan).ToList())
        {
            int since = GetSince(player);
            // Nobody knows the day, but it is always the same one
            foreach (int years in YearMarks)
                if (new DateTime(since + years, 7, 1).AddDays(player.Id * 37 % 300) == today.Date)
                    yield return WriteAnniversary(player, "years", years, years >= 10, today);

            var count = Count(player);
            State.Counts.TryGetValue(player.Id, out var before);
            State.Counts[player.Id] = count;
            if (before == null) continue;
            foreach (int matches in MatchMarks.Where(m => before.Matches < m && count.Matches >= m))
                yield return WriteAnniversary(player, "matches", matches, matches >= 200, today);
            foreach (int goals in GoalMarks.Where(m => before.Goals < m && count.Goals >= m))
                yield return WriteAnniversary(player, "goals", goals, goals >= 100, today);
        }
        var ids = _team.Players.Select(p => p.Id).ToHashSet();
        foreach (int gone in State.Counts.Keys.Where(id => !ids.Contains(id)).ToList()) State.Counts.Remove(gone);
    }

    private PressStory WriteAnniversary(Player player, string kind, int mark, bool isBig, DateTime today)
    {
        var count = Count(player);
        int years = kind == "years" ? mark : _staff.GetYears(player, today);
        // The number in the text is the one that is celebrated
        var shown = kind switch { "matches" => count with { Matches = mark }, "goals" => count with { Goals = mark }, _ => count };
        return Write(player, kind, years, shown, null, today, isBig, 0, false) ?? new PressStory
        {
            Date = today, PlayerId = player.Id, Player = player, Text = Tr.F($"{player.ShortName} celebrates an anniversary at the club.")
        };
    }

    private PressStory? WriteFarewell(Player player, Team? club, long fee, DateTime day, DateTime today, PressCount? known = null)
    {
        if (State.Departed.ContainsKey(player.Id)) return null;
        State.Departed[player.Id] = day;
        int years = Math.Max(0, day.Year - GetSince(player));
        var count = known ?? Count(player);
        // The more noise around a club, the more players are stars
        int stars = Heat switch { PressHeat.Quiet => 1, PressHeat.Normal => 2, _ => 4 };
        bool isLegend = years >= LegendYears || count.Matches >= LegendMatches;
        bool isStar = _team.Players.Count(p => p.MainSkill > player.MainSkill) < stars;
        string kind = isLegend ? "legend" : isStar ? "star" : years <= 1 ? "guest" : club == null ? "released" : "farewell";
        return Write(player, kind, years, count, club, today, isLegend || isStar, fee, true);
    }

    private PressStory? Write(Player player, string kind, int years, PressCount count, Team? club, DateTime today, bool isBig, long fee, bool isDeparture)
    {
        var fitting = _texts.Where(t => t.Kind == kind && Fits(t, years, count, club)).ToList();
        if (Pick(fitting) is not { } text) return null;
        var story = new PressStory
        {
            Date = today, PlayerId = player.Id, Player = player, IsBig = isBig, IsDeparture = isDeparture,
            Headline = Fill(text.GetTitle(), player, years, count, club), Text = Fill(text.GetText(), player, years, count, club),
            Caption = $"{player.FullName}, {player.GetAge(today)}"
        };
        if (!isBig) return story;
        int since = GetSince(player);
        story.Facts.Add(new PressFact(Tr.T("At the club"), isDeparture ? $"{since} - {today.Year}" : Tr.F($"since {since}")));
        story.Facts.Add(new PressFact(Tr.T("League matches"), count.Matches.ToString()));
        if (player.Position != Position.GK) story.Facts.Add(new PressFact(Tr.T("Goals"), count.Goals.ToString()));
        if (isDeparture) story.Facts.Add(new PressFact(Tr.T("New club"), club?.Name ?? Tr.T("none yet")));
        if (fee > 0) story.Facts.Add(new PressFact(Tr.T("Transfer fee"), Tr.F($"{fee:N0} euros")));
        if (Pick(_texts.Where(t => t.Kind == "filler").ToList()) is { } filler) story.Filler = Fill(filler.GetText(), player, years, count, club);
        return story;
    }

    /// <summary>No text about goals of somebody who does not score, and none about a new club without one.</summary>
    private static bool Fits(PressText text, int years, PressCount count, Team? club)
    {
        bool Has(string key) => text.En.Contains(key) || text.Title.Values.Any(t => t.Contains(key));
        return !(Has("{newclub}") && club == null) && !(Has("{goals}") && count.Goals < 10) && !(Has("{matches}") && count.Matches < 10) && !(Has("{years}") && years < 2);
    }

    private PressText? Pick(List<PressText> fitting)
    {
        var fresh = fitting.Where(t => !State.Shown.Contains(t.En)).ToList();
        if (fresh.Count == 0) fresh = fitting;
        if (fresh.Count == 0) return null;
        var text = fresh[_random.Next(fresh.Count)];
        State.Shown.Remove(text.En);
        State.Shown.Add(text.En);
        if (State.Shown.Count > MaxShown) State.Shown.RemoveAt(0);
        return text;
    }

    private string Fill(string text, Player? player, int years, PressCount count, Team? club) => text
        .Replace("{name}", player?.ShortName).Replace("{newclub}", club?.Name).Replace("{club}", _team.Name)
        .Replace("{years}", years.ToString()).Replace("{matches}", count.Matches.ToString()).Replace("{goals}", count.Goals.ToString());

    private void Remember()
    {
        foreach (var (id, since) in _staff.Data.Since ?? new()) _since[id] = since;
    }

    private int GetSince(Player player) => _since.GetValueOrDefault(player.Id, _season.Year);

    /// <summary>League matches and goals for the club, with a guess for the years before the game started.</summary>
    private PressCount Count(Player player)
    {
        if (_past == null)
        {
            var seasons = _readSeasons().Where(s => s.Year < _season.Year).ToList();
            _firstYear = seasons.Select(s => s.Year).DefaultIfEmpty(_season.Year).Min();
            _past = seasons.GroupBy(s => s.PlayerId).ToDictionary(g => g.Key, g => new PressCount(g.Sum(s => s.Matches), g.Sum(s => s.Goals)));
        }
        var past = _past.GetValueOrDefault(player.Id) ?? new PressCount(0, 0);
        var now = _season.Leagues.Select(l => l.Results.GetStats(player)).OfType<TopScorerEntry>().ToList();
        var guess = Guess(player, _firstYear - GetSince(player));
        return new PressCount(past.Matches + guess.Matches + now.Sum(s => s.Matches), past.Goals + guess.Goals + now.Sum(s => s.Goals));
    }

    /// <summary>Always the same for one player, like his years at the club.</summary>
    private static PressCount Guess(Player player, int years)
    {
        if (years <= 0) return new PressCount(0, 0);
        var random = new Random(player.Id * 53);
        int matches = (int)(years * (12 + random.NextDouble() * 16));
        double goals = player.Position switch
        {
            Position.GK => 0,
            Position.ST => 0.35,
            Position.AM or Position.RW or Position.LW => 0.2,
            Position.CM or Position.RM or Position.LM => 0.1,
            _ => 0.04
        };
        return new PressCount(matches, (int)(matches * goals * (0.6 + random.NextDouble() * 0.8)));
    }
}
