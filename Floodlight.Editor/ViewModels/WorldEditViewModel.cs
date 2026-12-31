using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

public record LeagueRow(League League, string Text)
{
    public override string ToString() => Text;
}

public record TeamRow(Team Team, string Name);

public record PlayerRow(Player Player, string Position, string Name, string Age, string Strength);

/// <summary>Team or player that was found.</summary>
public record FoundRow(Team Team, Player? Player, string Name, string Details);

/// <summary>Teams and players of one database.</summary>
public partial class WorldEditViewModel : ViewModelBase, IDisposable
{
    private const int PlayersPerPage = 22;
    private const int MaxFound = 6;
    // First day of a new game
    private DateTime Start => _editor.Start;

    // The right column shows one of them
    private const string PlayerPage = "Player", TeamPage = "Team", StadiumPage = "Stadium", FilesPage = "Files", TiesPage = "Ties";

    private readonly StartWorld _world;
    private readonly WorldEditor _editor;
    private readonly Action _onClose;
    private bool _isLoading;

    public string Title => _world.Name;

    [ObservableProperty] private List<LeagueRow> _leagues = [];
    [ObservableProperty] private LeagueRow? _selectedLeague;
    [ObservableProperty] private List<TeamRow> _teams = [];
    [ObservableProperty] private TeamRow? _selectedTeam;
    public PagedList<PlayerRow> Players { get; } = new(PlayersPerPage);
    [ObservableProperty] private PlayerRow? _selectedPlayer;
    [ObservableProperty] private PlayerEditViewModel? _player;
    [ObservableProperty] private string _squadText = string.Empty;
    [ObservableProperty] private string _squadWarning = string.Empty;

    [ObservableProperty] private string _search = string.Empty;
    [ObservableProperty] private List<FoundRow> _found = [];
    [ObservableProperty] private bool _hasNothingFound;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlayerPage), nameof(IsTeamPage), nameof(IsStadiumPage), nameof(IsFilesPage), nameof(IsTiesPage))]
    private string _editPage = TeamPage;
    public bool IsPlayerPage => EditPage == PlayerPage;
    public bool IsTeamPage => EditPage == TeamPage;
    public bool IsStadiumPage => EditPage == StadiumPage;
    public bool IsFilesPage => EditPage == FilesPage;
    public bool IsTiesPage => EditPage == TiesPage;
    [ObservableProperty] private TiesViewModel? _ties;
    [ObservableProperty] private TeamEditViewModel? _teamEdit;
    [ObservableProperty] private LeagueEditViewModel? _leagueEdit;
    [ObservableProperty] private CupEditViewModel? _cupEdit;

    // Where the team goes to, only within the country
    [ObservableProperty] private List<LeagueRow> _swapLeagues = [];
    [ObservableProperty] private LeagueRow? _swapLeague;
    [ObservableProperty] private List<TeamRow> _swapTeams = [];
    [ObservableProperty] private TeamRow? _swapTeam;

    [ObservableProperty] private bool _hasChanges;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _closeText = string.Empty;
    [ObservableProperty] private string _removeText = string.Empty;
    private bool _isCloseAsked, _isRemoveAsked;

    // Where the player goes to
    [ObservableProperty] private LeagueRow? _targetLeague;
    [ObservableProperty] private List<TeamRow> _targetTeams = [];
    [ObservableProperty] private TeamRow? _targetTeam;

    public WorldEditViewModel(StartWorld world, Action onClose, WorldEditor? editor = null)
    {
        _world = world;
        _onClose = onClose;
        _editor = editor ?? new WorldEditor(world.Path);
        ShowLeagues();
        _openCountry = SelectedLeague?.League.CountryId;
        ShowTree();
        ShowButtons();
        ShowRemoveTexts();
    }

    public void Dispose() => _editor.Dispose();

    public bool IsSaved { get; private set; }

    private void ShowLeagues(int? leagueId = null, int? teamId = null)
    {
        Leagues = _editor.Leagues.Select(l => new LeagueRow(l, $"{l.Country?.Name}: {l.Name}")).ToList();
        SelectedLeague = Leagues.FirstOrDefault(l => l.League.Id == leagueId) ?? Leagues.FirstOrDefault(l => l.League.Rules != null) ?? Leagues[0];
        if (teamId != null) SelectedTeam = Teams.FirstOrDefault(t => t.Team.Id == teamId) ?? SelectedTeam;
    }

    private static List<TeamRow> GetTeams(LeagueRow? league) => league?.League.Teams.OrderBy(t => t.Name).Select(t => new TeamRow(t, t.Name)).ToList() ?? [];

    partial void OnSelectedLeagueChanged(LeagueRow? value)
    {
        if (_isLoading) return;
        OnPropertyChanged(nameof(LeagueName));
        LeagueEdit = value == null ? null : new LeagueEditViewModel(_editor, value.League, Changed, () => ChangeLeague(value.League));
        OnPropertyChanged(nameof(CanRemoveLeague));
        ForgetQuestion();
        SwapLeagues = value == null ? [] : Leagues.Where(l => l.League != value.League && l.League.CountryId == value.League.CountryId).ToList();
        SwapLeague = null;
        // Leagues in the background have no matches, so no club can go there
        Teams = GetTeams(value);
        SelectedTeam = Teams.FirstOrDefault();
        ShowTree();
    }

    [RelayCommand]
    private void ShowPage(string page) => EditPage = page;

    [RelayCommand]
    private void ShowTeams()
    {
        // The sounds for all clubs may be others now
        TeamEdit?.Sounds.Refresh();
        Section = TeamSection;
    }

    // For all clubs and databases
    [ObservableProperty] private SoundEditViewModel? _sounds;

    [RelayCommand]
    private void ShowSounds()
    {
        Sounds ??= new SoundEditViewModel(null, null, () => { });
        Sounds.Refresh();
        Section = SoundSection;
    }

    [RelayCommand]
    private void ShowCups()
    {
        if (CupEdit == null)
        {
            CupEdit = new CupEditViewModel(_editor, Changed);
            CupEdit.Show(SelectedLeague?.League.Country?.Code);
        }
        else CupEdit.Refresh();
        Section = CupSection;
    }

    partial void OnSwapLeagueChanged(LeagueRow? value)
    {
        SwapTeams = GetTeams(value);
        SwapTeam = null;
    }

    /// <summary>Both teams change their leagues, so all leagues keep their size.</summary>
    [RelayCommand]
    private void SwapWithTeam()
    {
        if (SelectedTeam == null || SwapTeam == null) return;
        var (team, other) = (SelectedTeam.Team, SwapTeam.Team);
        _editor.SwapTeams(team, other);
        ShowMove(team, Tr.F($"{team.Name} and {other.Name} have changed places."));
    }

    [RelayCommand]
    private void MoveTeam()
    {
        if (SelectedTeam == null || SwapLeague == null) return;
        var team = SelectedTeam.Team;
        _editor.MoveTeam(team, SwapLeague.League);
        ShowMove(team, Tr.F($"{team.Name} now plays in {team.League.Name}."));
    }

    private void ShowMove(Team team, string text)
    {
        SelectedLeague = Leagues.First(l => l.League == team.League);
        SelectedTeam = Teams.First(t => t.Team == team);
        ShowTree();
        Changed();
        Message = text;
    }

    partial void OnSelectedTeamChanged(TeamRow? value)
    {
        if (_isLoading) return;
        OnPropertyChanged(nameof(TeamName));
        ShowPlayers(isNewTeam: true);
        // After the players, an estimated stadium depends on them
        ForgetQuestion();
        TeamEdit = value == null ? null : new TeamEditViewModel(_editor, value.Team, Changed);
        Ties = value == null ? null : new TiesViewModel(_editor, value.Team, Leagues, Changed);
    }

    partial void OnSelectedPlayerChanged(PlayerRow? value)
    {
        if (_isLoading) return;
        _isRemoveAsked = false;
        ShowButtons();
        Player = value == null ? null : new PlayerEditViewModel(_editor, value.Player, OnPlayerChanged);
        if (Player != null) EditPage = PlayerPage;
        else if (IsPlayerPage) EditPage = TeamPage;
    }

    private void ShowPlayers(Player? selected = null, bool isNewTeam = false)
    {
        var players = SelectedTeam == null ? [] : _editor.GetPlayers(SelectedTeam.Team);
        var rows = players.OrderBy(p => Array.IndexOf(PlayerGenerator.AllPositions, p.Position)).ThenByDescending(p => p.MainSkill).ThenBy(p => p.ShortName)
            .Select(p => new PlayerRow(p, Tr.Short(p.Position), p.FullName, p.GetAge(Start).ToString(), $"{p.MainSkill:0.0}")).ToList();
        _isLoading = true;
        Players.Set(rows, isNewTeam);
        SelectedPlayer = null;
        _isLoading = false;

        int keepers = players.Count(p => p.Position == Position.GK);
        SquadText = Tr.F($"{players.Count} players, strength {players.Select(p => p.MainSkill).DefaultIfEmpty().Average():0.0}, age {players.Select(p => p.GetAge(Start)).DefaultIfEmpty().Average():0.0}");
        SquadWarning = players.Count < WorldEditor.SmallestSquad ? Tr.F($"The squad is too small, it needs at least {WorldEditor.SmallestSquad} players.")
            : keepers < WorldEditor.Goalkeepers ? Tr.F($"The squad needs at least {WorldEditor.Goalkeepers} goalkeepers.") : "";

        if (selected != null) SelectPlayer(selected);
        else
        {
            Player = null;
            if (IsPlayerPage) EditPage = TeamPage;
        }
    }

    private void SelectPlayer(Player player)
    {
        // Also on one of the other pages
        while (Players.PreviousCommand.CanExecute(null)) Players.PreviousCommand.Execute(null);
        while (Players.Page.All(r => r.Player != player) && Players.NextCommand.CanExecute(null)) Players.NextCommand.Execute(null);
        SelectedPlayer = Players.Page.FirstOrDefault(r => r.Player == player);
    }

    private void OnPlayerChanged()
    {
        Changed();
        // Only the row, otherwise the field would lose the cursor
        if (SelectedPlayer is not { } old || Player == null) return;
        int index = Players.Page.IndexOf(old);
        if (index < 0) return;
        var p = old.Player;
        _isLoading = true;
        SelectedPlayer = Players.Page[index] = new PlayerRow(p, Tr.Short(p.Position), p.FullName, p.GetAge(Start).ToString(), $"{p.MainSkill:0.0}");
        _isLoading = false;
    }

    private void Changed()
    {
        HasChanges = _editor.HasChanges;
        (Message, IsError) = ("", false);
        _isCloseAsked = false;
        ForgetQuestion();
        ShowButtons();
    }

    private void ShowButtons()
    {
        CloseText = _isCloseAsked ? Tr.T("Close without saving?") : Tr.T("◀ Databases");
        RemoveText = _isRemoveAsked ? Tr.T("Really remove?") : Tr.T("Remove player");
    }

    public string LeagueName
    {
        get => SelectedLeague?.League.Name ?? "";
        set
        {
            if (SelectedLeague == null || string.IsNullOrWhiteSpace(value) || value == SelectedLeague.League.Name) return;
            SelectedLeague.League.Name = value.Trim();
            _isLoading = true;
            int index = Leagues.IndexOf(SelectedLeague);
            Leagues = _editor.Leagues.Select(l => new LeagueRow(l, $"{l.Country?.Name}: {l.Name}")).ToList();
            SelectedLeague = Leagues[index];
            _isLoading = false;
            ShowTree();
            Changed();
            OnPropertyChanged();
        }
    }

    public string TeamName
    {
        get => SelectedTeam?.Team.Name ?? "";
        set
        {
            if (SelectedTeam == null || string.IsNullOrWhiteSpace(value) || value == SelectedTeam.Team.Name) return;
            SelectedTeam.Team.Name = value.Trim();
            _isLoading = true;
            // The order stays until the league is opened again
            int index = Teams.IndexOf(SelectedTeam);
            Teams = Teams.Select(t => new TeamRow(t.Team, t.Team.Name)).ToList();
            SelectedTeam = Teams[index];
            _isLoading = false;
            Changed();
            OnPropertyChanged();
        }
    }

    // --- Search ---

    partial void OnSearchChanged(string value)
    {
        if (value.Trim().Length < 3)
        {
            (Found, HasNothingFound) = ([], false);
            return;
        }
        var (teams, players) = _editor.Find(value, MaxFound);
        var byId = _editor.Leagues.SelectMany(l => l.Teams).ToDictionary(t => t.Id);
        Found = teams.Select(t => new FoundRow(t, null, t.Name, t.League?.Name ?? ""))
            .Concat(players.Where(p => p.TeamId is { } id && byId.ContainsKey(id)).Select(p => new FoundRow(byId[p.TeamId!.Value], p, p.FullName, byId[p.TeamId.Value].Name)))
            .Take(2 * MaxFound).ToList();
        HasNothingFound = Found.Count == 0;
    }

    [RelayCommand]
    private void ShowFound(FoundRow? row)
    {
        if (row == null) return;
        Section = TeamSection;
        SelectedLeague = Leagues.FirstOrDefault(l => l.League == row.Team.League);
        SelectedTeam = Teams.FirstOrDefault(t => t.Team == row.Team);
        if (row.Player != null) SelectPlayer(row.Player);
        Search = "";
    }

    // --- Players ---

    [RelayCommand]
    private void AddPlayer()
    {
        if (SelectedTeam == null) return;
        var player = _editor.AddPlayer(SelectedTeam.Team, Start);
        ShowPlayers(player);
        Changed();
    }

    [RelayCommand]
    private void RemovePlayer()
    {
        if (Player == null) return;
        if (!_isRemoveAsked)
        {
            _isRemoveAsked = true;
            ShowButtons();
            return;
        }
        _isRemoveAsked = false;
        _editor.Remove(Player.Player);
        ShowPlayers();
        Changed();
    }

    partial void OnTargetLeagueChanged(LeagueRow? value)
    {
        TargetTeams = GetTeams(value);
        TargetTeam = null;
    }

    [RelayCommand]
    private void MovePlayer()
    {
        if (Player == null || TargetTeam == null || TargetTeam.Team == SelectedTeam?.Team) return;
        string name = Player.Player.FullName, team = TargetTeam.Team.Name;
        _editor.Move(Player.Player, TargetTeam.Team);
        ShowPlayers();
        Changed();
        Message = Tr.F($"{name} now plays for {team}.");
    }

    // --- File ---

    [RelayCommand]
    private void Save()
    {
        if (_editor.GetProblems() is { Count: > 0 })
        {
            // The game would stop at the end of the season
            bool isCup = _editor.HasCupProblems;
            if (isCup) ShowCups();
            else ShowLeagueView();
            (Message, IsError) = (isCup ? Tr.T("Not saved: The cups do not fit together yet.") : Tr.T("Not saved: The leagues do not fit together yet."), true);
            return;
        }
        try
        {
            _editor.Save();
            IsSaved = true;
            Changed();
            Message = Tr.T("Saved.");
        }
        catch (Exception ex)
        {
            (Message, IsError) = (Tr.F($"Saving has failed: {ex.InnerException?.Message ?? ex.Message}"), true);
        }
    }

    [RelayCommand]
    private void Discard()
    {
        int? league = SelectedLeague?.League.Id, team = SelectedTeam?.Team.Id;
        Player = null;
        TargetLeague = null;
        _editor.Discard();
        IsNewLeague = false;
        ShowLeagues(league, team);
        ShowTree();
        // It still has the old cups
        string? country = CupEdit?.SelectedCountry?.Code;
        CupEdit = null;
        if (IsCupView)
        {
            ShowCups();
            CupEdit!.Show(country);
        }
        Changed();
        Message = Tr.T("All changes since the last save are gone.");
    }

    [RelayCommand]
    private void Close()
    {
        if (HasChanges && !_isCloseAsked)
        {
            _isCloseAsked = true;
            ShowButtons();
            return;
        }
        _onClose();
    }
}
