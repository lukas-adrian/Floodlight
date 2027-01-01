using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;

namespace Floodlight.ViewModels;

// Message to close the PlayerDetailView
public class ClosePlayerDetailMessage { }

/// <summary>Opens the details of a player from any screen. List = the players of the arrows, without it the team of the player.</summary>
public record ShowPlayerDetailMessage(Player Player, IReadOnlyList<Player>? List = null);

/// <summary>Puts a player on the watchlist or takes him away from it.</summary>
public record WatchPlayerMessage(Player Player);

/// <summary>Asks if a player is on the watchlist. Null for the own ones, they can not be watched.</summary>
public class IsWatchedRequest(Player player) : RequestMessage<bool?>
{
    public Player Player { get; } = player;
}

public record DetailRow(string Name, string Value);

public record PlayerValueRow(string Name, double Value, string ValueText);

/// <summary>One season in one competition.</summary>
public record PlayerSeasonRow(string Season, string TeamName, string Competition, int Matches, int Goals, int Assists, int CleanSheets,
    string Cards, string Rating, Team? Team = null);

/// <summary>Picture of a skill with its name as tooltip.</summary>
public record SkillImage(string Path, string Name, string Color);

/// <summary>Strength, contract, statistics and stations of a player.</summary>
public partial class PlayerDetailViewModel : ViewModelBase
{
    private static List<SkillImage> GetImages(IEnumerable<PlayerSkill> skills) => skills
        .Select(s => new SkillImage(StyleService.FindImage(StyleService.CurrentStyleName, StyleService.CurrentTier, "Skills", $"{s.Type}.png") ?? "", Tr.Name(s.Type),
            s.Level > 0 ? "#1E8449" : "#C0392B")).Where(i => i.Path != "").ToList();

    [ObservableProperty]
    private Player _player;

    private readonly HumorService? _humor;
    private readonly DateTime _today;
    // Visit in hospital, only for longer injuries
    [ObservableProperty] private bool _canVisit;
    [ObservableProperty] private string _visitText = string.Empty;

    public List<PlayerMenuEntry> GetVisitEntries() => _humor == null ? [] : PlayerMenuEntry.ForVisit(_humor, Player, _today, result =>
    {
        VisitText = $"{result.Text} ({result.Effect})";
        CanVisit = false;
    });

    // Players of the list the details were opened from
    private readonly IReadOnlyList<Player> _list;
    private readonly int _index;
    public bool HasList => _list.Count > 1;
    public string ListText => $"{_index + 1} / {_list.Count}";

    // Only players of other clubs
    [ObservableProperty] private bool _canWatch;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchText))]
    private bool _isWatched;
    public string WatchText => IsWatched ? "\u2605 " + Tr.T("Forget") : "\u2606 " + Tr.T("Remember");

    // For the drawn face
    public Team? Team { get; }
    public int Age { get; }

    public string Name { get; }
    public string Subtitle { get; }
    public string StrengthText { get; }
    public List<PlayerValueRow> Values { get; }
    public List<DetailRow> Personal { get; }
    public List<DetailRow> Contract { get; }
    public string Strengths { get; }
    public string Weaknesses { get; }
    public List<SkillImage> StrengthImages { get; }
    public List<SkillImage> WeaknessImages { get; }
    public PagedList<PlayerSeasonRow> Seasons { get; } = new(6);
    public PagedList<DetailRow> Stations { get; } = new(4);
    public bool HasNoStations => Stations.Page.Count == 0;

    public PlayerDetailViewModel(Player player, GameWorld gameWorld, WorldSeason world, SeasonArchive archive,
        HumorService? humor = null, IReadOnlyList<Player>? list = null, bool? isWatched = null)
    {
        _list = list ?? [player];
        _index = Math.Max(0, _list.ToList().IndexOf(player));
        CanWatch = isWatched != null;
        IsWatched = isWatched == true;
        _humor = humor;
        _today = gameWorld.CurrentDate;
        CanVisit = humor?.CanVisit(player, _today) == true;
        if (player.InjuryDaysRemaining > 0 && humor?.GetVisitInfo(player, _today).Last is { } visit) VisitText = Tr.F($"Visited on {visit:dd.MM.yyyy}");
        _player = player;
        var today = gameWorld.CurrentDate;
        var team = player.TeamId is { } teamId ? gameWorld.Teams.GetValueOrDefault(teamId) : null;
        string nation = player.NationalityId is { } nationId ? gameWorld.Countries.GetValueOrDefault(nationId)?.Name ?? "-" : "-";

        Team = team;
        Age = player.GetAge(today);
        Name = player.FullName;
        Subtitle = Tr.F($"{Tr.Short(player.Position)}, {player.GetAge(today)} years, {team?.Name ?? Tr.T("no club")}") + (team != null ? $" ({team.League.Name})" : "");
        StrengthText = player.MainSkill.ToString("0.0");
        Values =
        [
            new(Tr.T("Form"), player.Form * 5, player.Form.ToString("0")),
            new(Tr.T("Condition"), player.Condition, player.Condition.ToString("0")),
            new(Tr.T("Freshness"), player.Freshness, player.Freshness.ToString("0")),
            new(Tr.T("Motivation"), player.Motivation, player.Motivation.ToString("0"))
        ];

        string status = PlayerAvailability.GetText(player);
        Personal =
        [
            new(Tr.T("Born"), player.DateOfBirth.ToString("dd.MM.yyyy")),
            new(Tr.T("Nationality"), nation),
            new(Tr.T("Other positions"), PlayerCardViewModel.GetSideText(player) is { Length: > 0 } side ? side : "-"),
            .. PlayerCardViewModel.GetChangeText(player, today) is { Length: > 0 } change ? new DetailRow[] { new(Tr.T("Change of position"), change) } : [],
            new(Tr.T("Foot"), Tr.Name(player.StrongFoot, "_Long")),
            new(Tr.T("Shirt number"), player.ClubJerseyNumber.ToString()),
            new(Tr.T("Talent"), Tr.Name(Talents[Math.Clamp(player.Talent, 0, Talents.Length - 1)])),
            new(Tr.T("Character"), Join(player.Character1, player.Character2)),
            new(Tr.T("Type"), Join(player.Property1, player.Property2)),
            new(Tr.T("Status"), status == "" ? Tr.T("Available") : status)
        ];
        Contract =
        [
            new(Tr.T("Value"), FinanceViewModel.FormatMoney(PlayerMarket.GetValue(player, today))),
            new(Tr.T("Wage per season"), FinanceViewModel.FormatMoney(player.WageEur)),
            new(Tr.T("Contract until"), $"30.06.{player.ContractValidUntil}")
        ];
        AddTerms(player.Terms, gameWorld);
        Strengths = string.Join(", ", player.Skills.Where(s => s.Level > 0).Select(s => Tr.Name(s.Type)));
        Weaknesses = string.Join(", ", player.Skills.Where(s => s.Level < 0).Select(s => Tr.Name(s.Type)));
        StrengthImages = GetImages(player.Skills.Where(s => s.Level > 0));
        WeaknessImages = GetImages(player.Skills.Where(s => s.Level < 0));
        if (Strengths == "") Strengths = "-";
        if (Weaknesses == "") Weaknesses = "-";

        Seasons.Set(GetSeasons(player, gameWorld, world, archive));
        Stations.Set(archive.GetTransfers(player).Select(t => new DetailRow($"{t.Date:dd.MM.yyyy}  {t.From?.Name ?? Tr.T("no club")} > {t.To.Name}",
            t.Kind switch
            {
                TransferKind.Loan    => t.Fee > 0 ? Tr.F($"Loan, {FinanceViewModel.FormatMoney(t.Fee)}") : Tr.T("Loan"),
                TransferKind.LoanEnd => Tr.T("Loan ended"),
                _                    => t.Fee > 0 ? FinanceViewModel.FormatMoney(t.Fee) : Tr.T("free")
            })));
    }

    private void AddTerms(PlayerTerms terms, GameWorld gameWorld)
    {
        void Add(string name, long amount)
        {
            if (amount > 0) Contract.Add(new DetailRow(name, FinanceViewModel.FormatMoney(amount)));
        }

        Add(Tr.T("Per match"), terms.AppearanceBonus);
        Add(Tr.T("Per goal"), terms.GoalBonus);
        Add(Tr.T("Per clean sheet"), terms.CleanSheetBonus);
        Add(Tr.T("Title or promotion"), terms.SuccessBonus);
        Add(Tr.T("Release clause"), terms.ReleaseClause);
        if (terms.LoanOwnerId is { } owner) Contract.Add(new DetailRow(Tr.T("On loan from"), gameWorld.Teams[owner].Name));
        if (terms.IsOnLoan) Add(Tr.T("Buy option"), terms.BuyOption ?? 0);
        if (terms.NextTeamId is { } next) Contract.Add(new DetailRow(Tr.T("Goes to"), gameWorld.Teams[next].Name));
    }

    [RelayCommand] private void Previous() => Turn(-1);
    [RelayCommand] private void Next() => Turn(1);

    /// <summary>After the last player comes the first one.</summary>
    private void Turn(int step) => WeakReferenceMessenger.Default.Send(
        new ShowPlayerDetailMessage(_list[(_index + step + _list.Count) % _list.Count], _list));

    [RelayCommand]
    private void ToggleWatched()
    {
        WeakReferenceMessenger.Default.Send(new WatchPlayerMessage(Player));
        IsWatched = !IsWatched;
    }

    [RelayCommand]
    private void ShowClub()
    {
        if (Team != null) WeakReferenceMessenger.Default.Send(new ShowClubMessage(Team.Id));
    }

    [RelayCommand]
    private void Plan() => WeakReferenceMessenger.Default.Send(new PlanAppointmentMessage(Player));

    private static List<PlayerSeasonRow> GetSeasons(Player player, GameWorld gameWorld, WorldSeason world, SeasonArchive archive)
    {
        static string Season(int year) => $"{year}/{(year + 1) % 100:00}";
        static string Rating(double? rating) => rating is { } note ? MatchNoteText.Get(note, "0.00") : "-";

        var rows = new List<PlayerSeasonRow>();
        foreach (var league in world.Leagues)
            if (league.Results.GetStats(player) is { } s)
                rows.Add(new PlayerSeasonRow(Season(world.Year), s.Team.Name, league.League.Name, s.Matches, s.Goals, s.Assists, s.CleanSheets,
                    $"{s.YellowCards} / {s.RedCards}", Rating(s.AverageRating), s.Team));
        foreach (var cup in world.Cups)
            if (cup.GetStats(player.Id) is { } s)
                rows.Add(new PlayerSeasonRow(Season(world.Year), gameWorld.Teams[s.TeamId].Name, cup.Name, s.Matches, s.Goals, s.Assists,
                    s.CleanSheets, $"{s.YellowCards} / {s.RedCards}", "-", gameWorld.Teams[s.TeamId]));
        // A finished season is still loaded until the next one starts
        rows.AddRange(archive.GetCareer(player).Where(c => c.Year != world.Year).Select(c => new PlayerSeasonRow(Season(c.Year), c.TeamName, c.LeagueName, c.Matches, c.Goals,
            c.Assists, c.CleanSheets, $"{c.YellowCards} / {c.RedCards}", Rating(c.Rating), gameWorld.Teams.Values.FirstOrDefault(t => t.Name == c.TeamName))));
        return rows;
    }

    // Player.Talent counts from 0 to 4
    private static readonly Talent[] Talents = [Talent.None, Talent.Low, Talent.Normal, Talent.High, Talent.Mega];

    private static string Join<T>(T first, T second) where T : struct, Enum
    {
        var values = new[] { first, second }.Where(v => Convert.ToInt32(v) != 0).Distinct().Select(v => Tr.Name(v)).ToList();
        return values.Count > 0 ? string.Join(", ", values) : "-";
    }

    [RelayCommand]
    private void Close()
    {
        WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
    }
}
