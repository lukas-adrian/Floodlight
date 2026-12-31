using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.Editor.ViewModels;

/// <summary>Row of the tree: a country, a league, or the group of all leagues in the background (neither of them).</summary>
public record TreeRow(Country? Country, League? League, string Name, string Details, bool IsSelected)
{
    public bool IsLeague => League != null;
}

/// <summary>The tree with all leagues, new leagues and clubs, and deleting them.</summary>
public partial class WorldEditViewModel
{
    private const int UsualTeams = 18;
    private const string LeagueSection = "Leagues", TeamSection = "Teams", CupSection = "Cups", SoundSection = "Sounds";
    private const string AskLeague = "league", AskTeam = "team";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeagueView), nameof(IsTeamView), nameof(IsCupView), nameof(IsSoundView))]
    private string _section = LeagueSection;
    public bool IsLeagueView => Section == LeagueSection;
    public bool IsTeamView => Section == TeamSection;
    public bool IsCupView => Section == CupSection;
    public bool IsSoundView => Section == SoundSection;

    // Nobody wants to hear a sound that cannot be stopped any more
    partial void OnSectionChanged(string value) => SoundPlayer.Preview(null);

    [ObservableProperty] private List<TreeRow> _tree = [];
    // Only one country is open, so the tree stays short. 0 = the leagues in the background
    private int? _openCountry;

    // Form for a new league
    [ObservableProperty] private bool _isNewLeague;
    public List<Country> Countries { get; private set; } = [];
    [ObservableProperty] private Country? _newCountry;
    [ObservableProperty] private string _newLeagueName = string.Empty;
    [ObservableProperty] private decimal? _newTeams = UsualTeams;
    [ObservableProperty] private decimal? _newStrength;
    [ObservableProperty] private string _newLeagueHint = string.Empty;

    [ObservableProperty] private string _removeTeamText = string.Empty;

    // What happens when the league is deleted, shown until the user decides
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemovingLeague))]
    private List<string> _leagueLosses = [];

    public bool IsRemovingLeague => LeagueLosses.Count > 0;
    private string? _asked;

    public bool CanRemoveLeague => Leagues.Count(l => l.League.Rules != null) > 1 || SelectedLeague?.League.Side != null;

    private void ShowTree()
    {
        var rows = new List<TreeRow>();
        void Add(League league) => rows.Add(new TreeRow(null, league, league.Rules == null ? $"{league.Country?.Name}: {league.Name}" : $"{league.Tier} · {league.Name}",
            league.Teams.Count.ToString(), league == SelectedLeague?.League && !IsNewLeague));

        foreach (var country in Leagues.Where(l => l.League.Rules != null).GroupBy(l => l.League.CountryId))
        {
            var first = country.First().League;
            bool isOpen = country.Key == _openCountry;
            rows.Add(new TreeRow(first.Country, null, $"{(isOpen ? "▼" : "▶")}  {first.Country?.Name}", Tr.F($"{country.Count()} leagues"), false));
            if (isOpen) foreach (var row in country) Add(row.League);
        }
        var others = Leagues.Where(l => l.League.Rules == null).ToList();
        if (others.Count > 0)
        {
            rows.Add(new TreeRow(null, null, $"{(_openCountry == 0 ? "▼" : "▶")}  {Tr.T("In the background")}", Tr.F($"{others.Count} leagues"), false));
            if (_openCountry == 0) foreach (var row in others) Add(row.League);
        }
        Tree = rows;
    }

    [RelayCommand]
    private void OpenRow(TreeRow? row)
    {
        if (row == null) return;
        if (row.League == null)
        {
            int key = row.Country?.Id ?? 0;
            _openCountry = _openCountry == key ? null : key;
        }
        else
        {
            IsNewLeague = false;
            SelectedLeague = Leagues.First(l => l.League == row.League);
        }
        ShowTree();
    }

    [RelayCommand]
    private void ShowLeagueView()
    {
        LeagueEdit?.Refresh();
        if (SelectedLeague?.League is { } league) _openCountry = league.Rules == null ? 0 : league.CountryId;
        ShowTree();
        Section = LeagueSection;
    }

    /// <summary>The club in the list of clubs, with its players.</summary>
    [RelayCommand]
    private void OpenTeam(TeamRow? row)
    {
        if (row == null) return;
        SelectedTeam = Teams.FirstOrDefault(t => t.Team == row.Team);
        ShowTeams();
    }

    /// <summary>Everything again after leagues or clubs were added, moved or deleted.</summary>
    private void ShowStructure(League? league, Team? team = null)
    {
        // It knows the old leagues
        CupEdit = null;
        SwapLeague = null;
        TargetLeague = null;
        ShowLeagues(league?.Id, team?.Id);
        _openCountry = SelectedLeague?.League is { } l ? l.Rules == null ? 0 : l.CountryId : null;
        ShowTree();
        Changed();
    }

    // --- New league ---

    [RelayCommand]
    private void AskNewLeague()
    {
        Countries = _editor.Countries;
        OnPropertyChanged(nameof(Countries));
        ForgetQuestion();
        IsNewLeague = true;
        NewLeagueName = "";
        NewTeams = UsualTeams;
        NewCountry = null;
        NewCountry = SelectedLeague?.League.Country;
        ShowTree();
    }

    partial void OnNewCountryChanged(Country? value)
    {
        if (value == null) return;
        NewStrength = (decimal)_editor.GetNewStrength(value);
        int levels = _editor.GetLevels(value.Id).Count;
        NewLeagueHint = Leagues.Any(l => l.League.CountryId == value.Id && l.League.Side != null) ? Tr.T("The league in the background gets matches, too, and stays the first one.")
            : levels == 0 ? Tr.T("It is the first league of this country.") : Tr.F($"It comes below the others as level {levels + 1}. You can move it afterwards.");
    }

    [RelayCommand]
    private void AddLeague()
    {
        if (NewCountry == null) return;
        string name = NewLeagueName.Trim();
        if (name == "")
        {
            (Message, IsError) = (Tr.T("The league needs a name."), true);
            return;
        }
        var league = _editor.AddLeague(NewCountry, name, (int)(NewTeams ?? UsualTeams), (double)(NewStrength ?? 5), Start);
        IsNewLeague = false;
        ShowStructure(league);
        Message = Tr.F($"{name} is there, with {league.Teams.Count} invented clubs.");
    }

    [RelayCommand]
    private void CancelNewLeague()
    {
        IsNewLeague = false;
        ShowTree();
    }

    // --- Leagues ---

    private void ChangeLeague(League league) => ShowStructure(league, SelectedTeam?.Team);

    [RelayCommand]
    private void RemoveLeague()
    {
        if (SelectedLeague is not { } row || !CanRemoveLeague) return;
        IsNewLeague = false;
        if (!Ask(AskLeague))
        {
            LeagueLosses = GetLosses(row.League);
            return;
        }
        bool hadCups = _editor.HasEuropeanCups;
        var country = row.League.CountryId;
        _editor.RemoveLeague(row.League);
        ShowStructure(_editor.Leagues.FirstOrDefault(l => l.CountryId == country) ?? _editor.Leagues[0]);
        Message = Tr.F($"{row.League.Name} is deleted.");
        if (hadCups && !_editor.HasEuropeanCups) (Message, IsError) = (Tr.F($"{row.League.Name} is deleted. Without this country there are no European cups any more."), true);
    }

    [RelayCommand]
    private void CancelRemove() => ForgetQuestion();

    private List<string> GetLosses(League league)
    {
        var loss = _editor.GetLoss(league);
        var lines = new List<string> { Tr.F($"{loss.Clubs} clubs and {loss.Players} players are deleted, too.") };
        foreach (var level in loss.Moving.GroupBy(l => l.Tier - 1))
            lines.Add(level.Count() == 1 ? Tr.F($"{level.First().Name} moves up to level {level.Key}.") : Tr.F($"{level.Count()} leagues move up to level {level.Key}."));
        if (loss.IsLast) lines.Add(Tr.F($"{league.Country?.Name} has no league with matches any more."));
        if (loss.LosesEurope) lines.Add(Tr.T("Without this country there are no European cups any more."));
        if (loss.HasOtherLevels) lines.Add(Tr.T("Promotion, relegation and the cup of this country may have to be adjusted. The editor shows what does not fit."));
        return lines;
    }

    // --- Clubs ---

    [RelayCommand]
    private void AddTeam()
    {
        if (SelectedLeague is not { } row) return;
        if (row.League.Teams.Count >= WorldEditor.BiggestLeague)
        {
            (Message, IsError) = (Tr.F($"A league can have at most {WorldEditor.BiggestLeague} clubs."), true);
            return;
        }
        var team = _editor.AddTeam(row.League, Start);
        ShowStructure(row.League, team);
        Message = Tr.F($"{team.Name} is new, with an invented squad.");
    }

    [RelayCommand]
    private void RemoveTeam()
    {
        if (SelectedTeam is not { } row || !Ask(AskTeam)) return;
        var league = row.Team.League;
        _editor.RemoveTeam(row.Team);
        ShowStructure(league);
        Message = Tr.F($"{row.Name} is deleted.");
    }

    /// <summary>The first click only asks.</summary>
    private bool Ask(string what)
    {
        bool isSure = _asked == what;
        _asked = isSure ? null : what;
        LeagueLosses = [];
        ShowRemoveTexts();
        return isSure;
    }

    private void ShowRemoveTexts()
    {
        RemoveTeamText = _asked == AskTeam ? Tr.F($"Really delete with {_editor.GetPlayers(SelectedTeam!.Team).Count} players?") : Tr.T("Delete club");
    }

    private void ForgetQuestion()
    {
        _asked = null;
        LeagueLosses = [];
        ShowRemoveTexts();
    }
}
