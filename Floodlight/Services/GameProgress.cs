using System.Collections.Generic;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.Services;

/// <summary>
/// Season progress that is saved and loaded besides the game world itself.
/// </summary>
public class GameProgress
{
    // League of the player
    public required League League { get; init; }
    // Club of the player, its league can change after a season
    public int TeamId { get; init; }
    // Fixtures and results of all leagues
    public required WorldSeason World { get; init; }
    public List<(Team Home, Team Away)[]> Fixtures => World.Get(League).Fixtures;
    public SeasonResults Results => World.Get(League).Results;
    public TrainingPlan? TrainingPlan { get; init; }
}

/// <summary>Training screen: training of the shown week and the preset of every season week.</summary>
public class TrainingPlan
{
    // 0 = plan of an old save, its weeks started on Tuesday and only 15 of them had a preset
    public int Version { get; set; }
    public int SelectedWeek { get; set; }
    // Index into the preset list, TrainingViewModel.NoPreset or TrainingViewModel.CustomPreset
    public List<int> WeekPresets { get; set; } = new();
    // Training types per day of the shown week, Monday first
    public List<List<string?>> Days { get; set; } = new();
    // Weeks the player has planned on their own: index of the week and training types per day
    public Dictionary<int, List<List<string?>>> CustomWeeks { get; set; } = new();
    // Weeks that still have the suggested preset
    public List<int> AutomaticWeeks { get; set; } = new();
    // Goes up every time the season is filled again, so the weeks come in another order
    public int Mix { get; set; }
}
