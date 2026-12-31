using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>An event of today with its player, null if it is about nobody.</summary>
public record OpenDecision(DecisionEvent Event, Player? Player, string Title, string Text, List<string> Choices);

/// <summary>Events with an answer of the manager. The answer works at once, at most one sequel comes later.</summary>
public class DecisionService
{
    private readonly DecisionCatalog _catalog;
    private readonly HumorService _humor;
    private readonly HouseManager _house;
    private readonly StadiumManager _stadium;
    private readonly BoardRoom _boards;
    private readonly GameWorld _gameWorld;
    private readonly WorldSeason _season;
    private readonly Team _team;
    private readonly Random _random;

    private HumorState State => _gameWorld.HumorState;

    public DecisionService(DecisionCatalog catalog, HumorService humor, StadiumManager stadium, BoardRoom boards, GameWorld gameWorld,
        WorldSeason season, Team team, Random random)
    {
        _catalog = catalog;
        _humor = humor;
        _stadium = stadium;
        _house = stadium.House;
        _boards = boards;
        _gameWorld = gameWorld;
        _season = season;
        _team = team;
        _random = random;
    }

    /// <summary>Mostly null. Never on a match day, the lineup is already made.</summary>
    public OpenDecision? RunDay(DateTime date, bool isMatchDay)
    {
        if (isMatchDay) return null;
        // Who has left the club takes his story with him
        State.Pending.RemoveAll(p => _team.Players.All(m => m.Id != p.PlayerId) || _catalog.Events.All(e => e.Id != p.Id));
        if (State.Pending.FirstOrDefault(p => p.Date <= date.Date) is { } pending)
        {
            State.Pending.Remove(pending);
            return Open(_catalog.Events.First(e => e.Id == pending.Id), _team.Players.First(p => p.Id == pending.PlayerId));
        }

        if ((date.Date - State.LastDecision).TotalDays < _catalog.Pause || _random.NextDouble() >= _catalog.PerYear / 365) return null;
        var candidates = _catalog.Events.Where(e => !e.IsSequel
            && (!State.Seen.TryGetValue(e.Id, out var last) || last.AddYears(_catalog.RepeatAfterYears) <= date)).ToList();
        while (candidates.Count > 0)
        {
            var choice = candidates[_random.Next(candidates.Count)];
            candidates.Remove(choice);
            if (Start(choice, date) is not { } open) continue;
            State.LastDecision = date.Date;
            State.Seen[choice.Id] = date.Date;
            return open;
        }
        return null;
    }

    /// <summary>Null if the event does not fit today.</summary>
    internal OpenDecision? Start(DecisionEvent item, DateTime date)
    {
        if (item.Condition.Months.Count > 0 && !item.Condition.Months.Contains(date.Month)) return null;
        if (!NeedsPlayer(item)) return Open(item, null);
        var players = _team.Players.Where(p => p.InjuryDaysRemaining == 0 && _humor.Fits(p, item.Condition, date)
            && State.Pending.All(s => s.PlayerId != p.Id)).ToList();
        return players.Count == 0 ? null : Open(item, players[_random.Next(players.Count)]);
    }

    private static bool NeedsPlayer(DecisionEvent item) => HumorCatalog.GetText(item.Texts).Contains("{player}");

    private OpenDecision Open(DecisionEvent item, Player? player) => new(item, player, Fill(HumorCatalog.GetText(item.Title), player),
        Fill(HumorCatalog.GetText(item.Texts), player), item.Choices.Select(c => Fill(HumorCatalog.GetText(c.Texts), player)).ToList());

    private string Fill(string text, Player? player) => text.Replace("{player}", player?.ShortName).Replace("{manager}", _humor.ManagerName).Replace("{club}", _team.Name);

    /// <summary>What comes of the answer and what it has changed.</summary>
    public (string Text, string Effect) Decide(OpenDecision open, int choice, DateTime date)
    {
        var outcomes = open.Event.Choices[choice].Outcomes;
        double roll = _random.NextDouble() * outcomes.Sum(o => o.Weight);
        var outcome = outcomes.FirstOrDefault(o => (roll -= o.Weight) < 0) ?? outcomes[^1];
        if (outcome.Later is { } later && open.Player is { } player)
            State.Pending.Add(new PendingDecision { Id = later.Id, PlayerId = player.Id, Date = date.Date.AddDays(_random.Next(later.Days.Min(), later.Days.Max() + 1)) });
        return (Fill(HumorCatalog.GetText(outcome.Texts), open.Player), Apply(outcome.Effects, open.Player));
    }

    private string Apply(DecisionEffects effects, Player? player)
    {
        var texts = new List<string>();
        if (_humor.Apply(effects, player) is { Length: > 0 } usual) texts.Add(usual);
        if (player != null && effects.Fine > 0)
        {
            long fine = PlayerMarket.Round(_house.GetFine(player) * effects.Fine);
            _season.Finances.Book(_team, FinanceCategory.Events, fine);
            texts.Add(Tr.F($"fine {fine:N0} euros"));
        }
        if (player != null && effects.Suspend > 0)
        {
            PlayerAvailability.Suspend(player, Competition.League, effects.Suspend);
            texts.Add(Tr.F($"suspended, league matches: {effects.Suspend}"));
        }
        if (effects.FanMood != 0)
        {
            _stadium.ChangeFanMood(effects.FanMood);
            texts.Add(Tr.F($"mood of the fans {effects.FanMood:+0.#;-0.#}"));
        }
        if (effects.BoardTrust != 0)
        {
            var board = _boards.Get(_team);
            board.Trust = Math.Clamp(board.Trust + effects.BoardTrust, 0, 100);
            texts.Add(Tr.F($"trust of the board {effects.BoardTrust:+0.#;-0.#}"));
        }
        if (effects.Discipline != 0)
        {
            _house.Data.Discipline = Math.Clamp(_house.Data.Discipline + effects.Discipline, 0, 100);
            texts.Add(Tr.F($"discipline {effects.Discipline:+0.#;-0.#}"));
        }
        return string.Join(", ", texts);
    }
}
