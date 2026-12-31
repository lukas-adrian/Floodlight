using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Bonuses which the manager promises after a draw. They are only paid if the team goes on to the next round.</summary>
public class CupBonuses
{
    // Share of the wages per season and the motivation it gives
    private static readonly (double Share, double Motivation)[] Levels = [(0.0025, 4), (0.005, 8), (0.01, 12)];

    private readonly List<CupBonus> _bonuses;
    private readonly TransferState _state;
    private readonly Team _team;
    private readonly WorldSeason _season;

    public CupBonuses(TransferState state, Team team, WorldSeason season)
    {
        _state = state;
        _bonuses = state.CupBonuses;
        _team = team;
        _season = season;
    }

    /// <summary>Possible bonuses from small to big.</summary>
    public List<CupBonus> GetChoices(Cup cup, CupRound round) => Levels.Select(level => new CupBonus
    {
        CupId = cup.Id, RoundName = round.Name, Motivation = level.Motivation,
        Amount = PlayerMarket.Round(ClubFinances.GetWages(_team) * level.Share)
    }).ToList();

    public CupBonus? Get(Cup cup, CupRound round) => _bonuses.FirstOrDefault(b => b.CupId == cup.Id && b.RoundName == round.Name);

    /// <summary>The promise can be changed until the first match of the round.</summary>
    public bool CanChange(Cup cup, CupRound round) => !round.IsLeaguePhase && round.IsDrawn && Get(cup, round)?.LastMatch == null
        && round.Legs[0].FirstOrDefault(m => m.Involves(_team.Id)) is { IsPlayed: false };

    /// <summary>Promises another bonus for the round, null = none.</summary>
    public void Choose(Cup cup, CupRound round, CupBonus? bonus)
    {
        if (!CanChange(cup, round)) return;
        if (Get(cup, round) is { } old) _bonuses.Remove(old);
        if (bonus != null) _bonuses.Add(bonus);
    }

    /// <summary>The team is keener on the match. A match that is prepared again changes nothing.</summary>
    public void Motivate(Cup cup, CupRound round, DateTime today)
    {
        if (Get(cup, round) is not { } bonus || bonus.LastMatch == today.Date) return;
        bonus.LastMatch = today.Date;
        foreach (var player in _team.Players) player.Motivation = Math.Clamp(player.Motivation + bonus.Motivation, 0, 100);
    }

    /// <summary>Pays for the rounds that are over.</summary>
    public void Settle(DateTime today)
    {
        foreach (var bonus in _bonuses.ToList())
        {
            var cup = _season.Cups.FirstOrDefault(c => c.Id == bonus.CupId);
            var round = cup?.Rounds.FirstOrDefault(r => r.Name == bonus.RoundName);
            if (cup != null && round is not { IsFinished: true }) continue;
            _bonuses.Remove(bonus);
            int index = round?.Legs[^1].FindIndex(m => m.Involves(_team.Id)) ?? -1;
            if (index < 0 || round!.GetWinner(index) != _team.Id) continue;
            _season.Finances.Book(_team, FinanceCategory.Bonuses, -bonus.Amount);
            _state.AddNews(today, Tr.F($"The team gets the bonus of {bonus.Amount:N0} euros for the {cup!.Name}."));
        }
    }
}
