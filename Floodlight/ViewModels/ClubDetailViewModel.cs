using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Opens the information about a club from any screen.</summary>
public record ShowClubMessage(int TeamId);

/// <summary>Information about a club and its squad. Players of other clubs can be bought from here.</summary>
public partial class ClubDetailViewModel : ViewModelBase
{
    private const int LastMatches = 6;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly TransferMarket _market;

    /// <summary>The club that is shown.</summary>
    public Team Club { get; }
    public string Name => Club.Name;
    public string Subtitle { get; }
    public string StrengthText { get; }
    public List<DetailRow> Facts { get; }
    public List<DetailRow> SquadFacts { get; }
    public List<MatchdayRow> Matches { get; }
    public bool HasNoMatches => Matches.Count == 0;
    public PagedList<DetailRow> History { get; } = new(8);
    public bool HasNoHistory => History.Page.Count == 0;
    public PagedList<TransferRow> Players { get; } = new(17);

    [ObservableProperty] private bool _isSquad;

    public ClubDetailViewModel(Team club, Team team, GameWorld gameWorld, WorldSeason world, SeasonArchive archive, TransferMarket market)
    {
        Club = club;
        _team = team;
        _gameWorld = gameWorld;
        _market = market;
        var today = gameWorld.CurrentDate;
        var season = world.Leagues.FirstOrDefault(l => l.League.Id == club.League.Id);
        var table = club.League.Table.GetSortedEntries();
        int place = table.FindIndex(e => e.Team.Id == club.Id) + 1;
        var entry = table.FirstOrDefault(e => e.Team.Id == club.Id);

        Subtitle = club.League is { Country: not null, Side: null } ? $"{club.League.Name}, {club.League.Country.Name}" : club.League.Name;
        StrengthText = PlayerMarket.GetStrength(club).ToString("0.0");
        Facts =
        [
            new(Tr.T("Place"), entry is { Played: > 0 } ? Tr.F($"{place}. with {entry.Points} points") : "-"),
            new(Tr.T("Good name"), ClubReputation.GetAttraction(club).ToString("0.0")),
            new(Tr.T("Fan base"), FanBase.Get(club).ToString("N0")),
            new(Tr.T("Stadium"), GetCapacity() is { } capacity ? Tr.F($"{capacity:N0} places") : "-")
        ];
        foreach (var group in gameWorld.Ties.GetAll(club).Where(t => gameWorld.Teams.ContainsKey(t.GetOther(club.Id))).GroupBy(t => t.Kind))
            Facts.Add(new DetailRow(ClubTieText.GetPlural(group.Key), string.Join(", ", group.Take(3).Select(t => gameWorld.Teams[t.GetOther(club.Id)].Name))));
        var players = club.Players;
        SquadFacts =
        [
            new(Tr.T("Players"), players.Count.ToString()),
            new(Tr.T("Average age"), players.Count > 0 ? players.Average(p => p.GetAge(today)).ToString("0.0") : "-"),
            new(Tr.T("Market value"), FinanceViewModel.FormatMoney(players.Sum(p => PlayerMarket.GetValue(p, today)))),
            new(Tr.T("Wages per year"), FinanceViewModel.FormatMoney(players.Sum(p => p.WageEur))),
            new(Tr.T("Best player"), players.MaxBy(p => p.MainSkill) is { } best ? $"{best.ShortName} ({best.MainSkill:0.0})" : "-")
        ];
        if (season?.Results.TopScorers.FirstOrDefault(s => s.Team.Id == club.Id && s.Goals > 0) is { } scorer)
            SquadFacts.Add(new DetailRow(Tr.T("Best scorer"), $"{scorer.Player.ShortName} ({scorer.Goals})"));

        Matches = season == null ? [] : season.Fixtures.SelectMany((round, i) => round.Where(m => m.Home.Id == club.Id || m.Away.Id == club.Id)
                .Select(m => (m.Home, m.Away, Result: season.Results.GetResult(m.Home, m.Away, i + 1))))
            .Where(m => m.Result != null).TakeLast(LastMatches).Reverse()
            .Select(m => new MatchdayRow(m.Home.Name, $"{m.Result!.HomeGoals} : {m.Result.AwayGoals}", m.Away.Name, "Transparent", m.Home, m.Away)).ToList();

        static string Season(int year) => $"{year}/{(year + 1) % 100:00}";
        History.Set(archive.GetSeasons(club).Select(s => (s.Year, Row: new DetailRow($"{Season(s.Year)}  {s.LeagueName}",
                s.Place == 1 ? Tr.T("Champion") : Tr.F($"Place {s.Place}"))))
            .Concat(archive.GetCupWins(club).Select(c => (c.Year, Row: new DetailRow($"{Season(c.Year)}  {c.Name}", Tr.T("Winner")))))
            .OrderByDescending(r => r.Year).Select(r => r.Row));
        Refresh();
    }

    /// <summary>The own stadium in detail, the others grow with their savings.</summary>
    // Only databases with their own pictures have one
    private const int StadiumWidth = 616;
    public Avalonia.Media.Imaging.Bitmap? StadiumPicture => Controls.PictureFiles.Get(Floodlight.Core.Services.World.WorldPack.Find(Club, Floodlight.Core.Services.World.PackKind.Stadiums), StadiumWidth);

    private int? GetCapacity()
    {
        if (Club.Id == _team.Id) return _gameWorld.HomeGround?.Capacity;
        if (StadiumStarts.Get(Club) is not { } start) return null;
        double growth = _gameWorld.TransferState.Boards.GetValueOrDefault(Club.Id)?.StadiumGrowth ?? 1;
        return (int)(Enum.GetValues<Core.Models.Stadium.SegmentLocation>().Select(start.GetPlaces).Sum(p => p.Standing + p.Seats + p.Vip) * growth) / 10 * 10;
    }

    /// <summary>After an appointment or a change of the watchlist.</summary>
    public void Refresh() => Players.Set(Club.Players.OrderBy(p => Array.IndexOf(PlayerGenerator.AllPositions, p.Position)).ThenByDescending(p => p.MainSkill)
        .Select(p => TransferViewModel.CreateRow(p, Club, _team, _gameWorld, _market, _gameWorld.CurrentDate)));

    [RelayCommand] private void ShowClub() => IsSquad = false;
    [RelayCommand] private void ShowSquad() => IsSquad = true;

    [RelayCommand]
    private void Plan(TransferRow? row)
    {
        if (row is { CanDeal: true }) WeakReferenceMessenger.Default.Send(new PlanAppointmentMessage(row.Player));
    }

    [RelayCommand]
    private void ToggleWatched(TransferRow? row)
    {
        if (row is { CanDeal: true }) WeakReferenceMessenger.Default.Send(new WatchPlayerMessage(row.Player));
    }

    [RelayCommand]
    private void Close() => WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
}
