using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Models;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Text = result from the point of view of the home team in the row. Several rounds have several lines.</summary>
public record ResultCell(string Text, string Color, string Tooltip);

public record ResultRow(Team Team, string RowColor, List<ResultCell> Cells);

/// <summary>All results of a season: home teams in the rows, away teams in the columns.</summary>
public record ResultMatrix(List<Team> Teams, List<ResultRow> Rows, double CellWidth)
{
    // Room for all columns together
    private const double Width = 700;

    public static ResultMatrix Build(List<Team> teams, List<TableMatch> matches, int myTeamId)
    {
        var results = matches.OrderBy(m => m.Matchday).ToLookup(m => (m.Home.Id, m.Away.Id));
        return new ResultMatrix(teams, teams.Select(home => new ResultRow(home, home.Id == myTeamId ? StyleTheme.OwnRow : "Transparent",
            teams.Select(away =>
            {
                var played = results[(home.Id, away.Id)].ToList();
                if (home == away) return new ResultCell("", StyleTheme.SoftText, "");
                string text = string.Join("\n", played.Select(m => $"{m.HomeGoals}:{m.AwayGoals}"));
                int difference = played.Sum(m => m.HomeGoals - m.AwayGoals);
                return new ResultCell(text, difference > 0 ? StyleTheme.Good : difference < 0 ? StyleTheme.Bad : StyleTheme.Text, $"{home.Name} - {away.Name}");
            }).ToList())).ToList(), System.Math.Min(40, System.Math.Floor(Width / System.Math.Max(1, teams.Count))));
    }
}
