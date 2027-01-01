using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>Notices who is injured, banned or back since the last look, for the news on the lineup screen.</summary>
public class FitnessNews(Team team, TransferState state)
{
    private const int MaxNews = 20;

    // Player id and what kept him away. A new game or a loaded save has nothing new
    private Dictionary<int, (bool IsInjured, HashSet<string> Bans)> _known = Look(team);

    public void Update(DateTime today)
    {
        var now = Look(team);
        foreach (var player in team.Players)
        {
            // New in the team
            if (!_known.TryGetValue(player.Id, out var before)) continue;
            var (isInjured, bans) = now[player.Id];
            if (isInjured && !before.IsInjured) Add(player, Tr.F($"{player.ShortName} injured, {player.InjuryDaysRemaining} days"), false);
            if (!isInjured && before.IsInjured) Add(player, Tr.F($"{player.ShortName} is fit again"), true);
            foreach (string name in bans.Except(before.Bans)) Add(player, Tr.F($"{player.ShortName} is banned ({Tr.T(name)})"), false);
            foreach (string name in before.Bans.Except(bans)) Add(player, Tr.F($"The ban of {player.ShortName} is over ({Tr.T(name)})"), true);
        }
        _known = now;
        if (state.TeamNews.Count > MaxNews) state.TeamNews.RemoveRange(MaxNews, state.TeamNews.Count - MaxNews);

        void Add(Player player, string text, bool isGood) => state.TeamNews.Insert(0, new PlayerNews(today, player.Id, text, isGood));
    }

    private static Dictionary<int, (bool, HashSet<string>)> Look(Team team) =>
        team.Players.ToDictionary(p => p.Id, p => (p.InjuryDaysRemaining > 0, p.Bans.Where(b => b.Matches > 0).Select(b => b.Competition).ToHashSet()));
}
