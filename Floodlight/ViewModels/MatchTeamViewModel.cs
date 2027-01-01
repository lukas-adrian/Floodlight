using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Services;
using Strings = Floodlight.Core.Resources.Strings;

namespace Floodlight.ViewModels;

public record MatchTacticOption<T>(T Value, string Text);

public enum MatchTeamTab
{
    Team,
    Statistics,
    Talks,
    Tactics
}

public record MatchStatRow(string Home, string Name, string Away);

/// <summary>Strength of one part of the team with the planned moves, and what they change.</summary>
public record TeamLineRow(string Name, string Own, string OwnColor, string Change, string ChangeColor, string Other);

/// <summary>Better player on the bench.</summary>
public record SubstitutionTip(string Text, string Gain);

/// <summary>Kind of team talk, the hint says when it fits.</summary>
public record TeamTalkOption(TeamTalkType Type, string Name, string Hint);

/// <summary>Player for the single talk, with his note.</summary>
public record TalkPlayer(Player Player, string Text);

/// <summary>
/// Side panel of the paused match: statistics, tactics, team talk and talks with single players.
/// Substitutions and positions are handled by MatchFormationViewModel.
/// </summary>
public partial class MatchTeamViewModel : ViewModelBase
{
    private readonly MatchDayOrchestrator _orchestrator;
    private readonly bool _isHome;
    // Called after every successful intervention
    private readonly Action _onChanged;
    private bool _isRefreshing;

    public List<MatchTacticOption<PlayStyle>> PlayStyles { get; } = BuildOptions<PlayStyle>("Tactics_PlayStyle_");
    public List<MatchTacticOption<SpecialTactic>> SpecialTactics { get; } = BuildOptions<SpecialTactic>("Tactics_SpecialTactic_");
    public List<TeamTalkOption> TeamTalks { get; } = Enum.GetValues<TeamTalkType>().Select(t => new TeamTalkOption(t, Tr.Name(t), GetTalkHint(t))).ToList();
    public List<MatchTacticOption<Commitment>> Commitments { get; } = BuildOptions<Commitment>("Tactics_Commitment_");
    public List<MatchTacticOption<Hardness>> Hardnesses { get; } = BuildOptions<Hardness>("Tactics_Hardness_");
    public List<MatchTacticOption<TimeWasting>> TimeWastings { get; } = BuildOptions<TimeWasting>("Tactics_TimeWasting_");
    public PlayerTalkType[] PlayerTalks { get; } = Enum.GetValues<PlayerTalkType>();
    public ICommand ResumeCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTeam), nameof(IsStatistics), nameof(IsTalks), nameof(IsTactics))]
    private MatchTeamTab _tab;

    public bool IsTeam => Tab == MatchTeamTab.Team;
    public bool IsStatistics => Tab == MatchTeamTab.Statistics;
    public bool IsTalks => Tab == MatchTeamTab.Talks;
    public bool IsTactics => Tab == MatchTeamTab.Tactics;

    [ObservableProperty] private List<MatchStatRow> _statistics = new();
    [ObservableProperty] private List<TeamLineRow> _teamLines = new();
    [ObservableProperty] private List<SubstitutionTip> _tips = new();
    [ObservableProperty] private bool _hasTips;
    [ObservableProperty] private List<TalkPlayer> _talkPlayers = new();
    [ObservableProperty] private TalkPlayer? _selectedTalkPlayer;
    [ObservableProperty] private string _talksText = "";
    // Players who stay on the pitch with the planned moves, null = no moves yet
    private HashSet<int>? _planned;
    [ObservableProperty] private MatchTacticOption<Commitment>? _selectedCommitment;
    [ObservableProperty] private bool _isPressing;
    [ObservableProperty] private string _pressingText = string.Empty;
    [ObservableProperty] private bool _isOffsideTrap;
    [ObservableProperty] private string _offsideTrapText = Tr.T("Offside trap");
    [ObservableProperty] private bool _isSweeperKeeper;
    [ObservableProperty] private bool _isWingPlay;
    [ObservableProperty] private bool _isLeftSide;
    [ObservableProperty] private bool _isRightSide;
    [ObservableProperty] private bool _isMiddle;
    [ObservableProperty] private bool _isDirtyTricks;
    [ObservableProperty] private MatchTacticOption<Hardness>? _selectedHardness;
    [ObservableProperty] private MatchTacticOption<TimeWasting>? _selectedTimeWasting;
    [ObservableProperty] private int _passingLength;
    [ObservableProperty] private int _passingRisk;
    [ObservableProperty] private int _positionalDiscipline;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GiveTeamTalkCommand))]
    private bool _isTeamTalkAvailable;

    [ObservableProperty] private int _substitutionsLeft;
    [ObservableProperty] private string _windowText = string.Empty;
    [ObservableProperty] private MatchTacticOption<PlayStyle>? _selectedPlayStyle;
    [ObservableProperty] private MatchTacticOption<SpecialTactic>? _selectedSpecialTactic;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _scoreText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;

    public MatchTeamViewModel(
        MatchDayOrchestrator orchestrator, bool isHome, Action onChanged, ICommand resumeCommand)
    {
        _orchestrator = orchestrator;
        _isHome = isHome;
        _onChanged = onChanged;
        ResumeCommand = resumeCommand;
    }

    /// <summary>Reads the current match state, called whenever the match is paused.</summary>
    public void Refresh()
    {
        var state = _orchestrator.GetLiveState();
        var squad = _isHome ? state.Home : state.Away;

        _isRefreshing = true;
        Title = state.IsHalfTime ? Tr.T("HALF TIME") : Tr.F($"MINUTE {state.CurrentMinute}");
        ScoreText = $"{state.Home.Team.Name} {state.HomeGoals} : {state.AwayGoals} {state.Away.Team.Name}";
        Message = string.Empty;
        IsTeamTalkAvailable = squad.LastTeamTalkHalf != state.CurrentHalf;
        SelectedPlayStyle = PlayStyles.First(o => o.Value == squad.Tactics.PlayStyle);
        SelectedSpecialTactic = SpecialTactics.First(o => o.Value == squad.Tactics.SpecialTactic);
        SelectedCommitment = Commitments.First(o => o.Value == squad.Tactics.Commitment);
        IsPressing = squad.Tactics.Pressing;
        PressingText = Tr.F($"Pressing ({PressingStrength.GetStrength(LiveMatchEngine.ToSquadGroup(squad)):0} %)");
        IsOffsideTrap = squad.Tactics.OffsideTrap;
        OffsideTrapText = Tr.F($"Offside trap ({OffsideTrap.GetStrength(LiveMatchEngine.ToSquadGroup(squad), squad.Tactics):0} %)");
        IsSweeperKeeper = squad.Tactics.SweeperKeeper;
        ShowSides(squad.Tactics.AttackSide);
        IsDirtyTricks = squad.Tactics.DirtyTricks;
        SelectedHardness = Hardnesses.First(o => o.Value == squad.Tactics.Hardness);
        SelectedTimeWasting = TimeWastings.First(o => o.Value == squad.Tactics.TimeWasting);
        PassingLength = squad.Tactics.PassingLength;
        PassingRisk = squad.Tactics.PassingRisk;
        PositionalDiscipline = squad.Tactics.PositionalDiscipline;
        _isRefreshing = false;

        _planned = null;
        Statistics = GetStatistics(state);
        ShowTalkPlayers();
    }

    /// <summary>
    /// Strength of the lineup with the planned moves, compared with the present one and the opponent.
    /// The form of the day stays hidden, it is not part of the numbers.
    /// </summary>
    public void ShowTeam(IReadOnlyList<(Player Player, TacticalZone Zone)> planned)
    {
        var state = _orchestrator.GetLiveState();
        var (squad, other) = _isHome ? (state.Home, state.Away) : (state.Away, state.Home);
        var slots = squad.PitchPlayers.Concat(squad.BenchPlayers).GroupBy(s => s.Player.Id).ToDictionary(g => g.Key, g => g.First());
        static List<(Player, TacticalZone)> Present(SquadMatchState team) => team.PitchPlayers.Where(p => p.IsOnPitch).Select(p => (p.Player, p.Zone)).ToList();
        var others = other.PitchPlayers.GroupBy(s => s.Player.Id).ToDictionary(g => g.Key, g => g.First());

        var now = GetLines(Present(squad), slots);
        var then = GetLines(planned, slots);
        var opponent = GetLines(Present(other), others);
        _planned = planned.Select(p => p.Player.Id).ToHashSet();
        ShowTalkPlayers();
        TeamLines = then.Select((line, i) =>
        {
            double change = line.Value - now[i].Value;
            string format = line.IsPercent ? "0" : "0.0";
            bool isChanged = line.Value > 0 && now[i].Value > 0 && Math.Abs(change) >= (line.IsPercent ? 0.5 : 0.05);
            string Text(double value) => value <= 0 ? "-" : value.ToString(format) + (line.IsPercent ? " %" : "");
            return new TeamLineRow(line.Name, Text(line.Value),
                line.Value >= opponent[i].Value ? StyleTheme.Good : StyleTheme.Bad,
                isChanged ? change.ToString($"+{format};-{format}") : "", change > 0 ? StyleTheme.Good : StyleTheme.Bad, Text(opponent[i].Value));
        }).ToList();

        Tips = SubstitutionsLeft > 0 ? GetTips(planned, squad, slots) : new();
        HasTips = Tips.Count > 0;
    }

    /// <summary>Planned substitutions already count, all of them together need one window.</summary>
    public void ShowSubstitutions(int left, bool isPlanned)
    {
        SubstitutionsLeft = left;
        var state = _orchestrator.GetLiveState();
        var squad = _isHome ? state.Home : state.Away;
        bool isFree = state.IsBreak || squad.LastWindowMinute == state.CurrentMinute;
        WindowText = squad.MaxWindows == 0 ? ""
            : state.IsBreak ? Tr.T("Substitutions in the break do not need a window.")
            : Tr.F($"Windows left: {squad.MaxWindows - squad.WindowsUsed - (isPlanned && !isFree ? 1 : 0)} of {squad.MaxWindows}. All players you change now need one together.");
    }

    private static double GetRating(PlayerMatchSlot slot, TacticalZone zone) =>
        slot.Player.CalculateMatchRating(TacticalZoneMapper.ToPosition(zone)) * slot.FitnessFactor;

    private static List<(string Name, double Value, bool IsPercent)> GetLines(
        IReadOnlyList<(Player Player, TacticalZone Zone)> players, Dictionary<int, PlayerMatchSlot> slots)
    {
        var formation = new Formation { Name = "Match" };
        foreach (var (player, zone) in players) formation.Slots.Add(new FormationSlot { Zone = zone, AssignedPlayer = player });
        var group = SquadGroup.FromMatchSquad(new MatchSquad { Formation = formation });
        var zones = players.ToDictionary(p => p.Player.Id, p => p.Zone);
        double factor = MatchIncidents.GetTeamFactor(players.Count);
        double Average(IEnumerable<Player> line) => line.Select(p => GetRating(slots[p.Id], zones[p.Id]) * factor).DefaultIfEmpty(0).Average();
        return
        [
            (Tr.T("Whole team"), Average(players.Select(p => p.Player)), false),
            (Tr.T("Goalkeeper"), Average(group.Keeper is { } keeper ? [keeper.Player] : []), false),
            (Tr.T("Defence"), Average(group.Defenders.Select(s => s.Player)), false),
            (Tr.T("Midfield"), Average(group.Midfielders.Select(s => s.Player)), false),
            (Tr.T("Attack"), Average(group.Attackers.Select(s => s.Player)), false),
            (Tr.T("Energy"), players.Select(p => (1 - slots[p.Player.Id].Fatigue) * 100).DefaultIfEmpty(0).Average(), true)
        ];
    }

    // At least that much better, otherwise the change is not worth it
    private const double MinGain = 0.3;
    private const int MaxTips = 3;

    /// <summary>What the assistant coach would do: every player of the bench only once, the biggest gain first.</summary>
    private static List<SubstitutionTip> GetTips(
        IReadOnlyList<(Player Player, TacticalZone Zone)> planned, SquadMatchState squad, Dictionary<int, PlayerMatchSlot> slots)
    {
        var used = planned.Select(p => p.Player.Id).ToHashSet();
        var pairs = from p in planned
                    let slot = slots[p.Player.Id]
                    from bench in squad.BenchPlayers
                    where !used.Contains(bench.Player.Id) && (bench.Player.Position == Position.GK) == (p.Zone == TacticalZone.Goalkeeper)
                    let gain = GetRating(bench, p.Zone) - GetRating(slot, p.Zone)
                    where gain >= MinGain
                    orderby gain descending
                    select (Out: slot, In: bench, Gain: gain);
        var tips = new List<SubstitutionTip>();
        foreach (var pair in pairs.ToList())
        {
            if (tips.Count == MaxTips) break;
            if (used.Contains(pair.In.Player.Id) || !used.Remove(pair.Out.Player.Id)) continue;
            used.Add(pair.In.Player.Id);
            string reason = pair.Out.IsInjured ? Tr.T("injured") : pair.Out.Fatigue > 0.5 ? Tr.T("tired") : "";
            tips.Add(new SubstitutionTip(Tr.F($"{pair.In.Player.ShortName} for {pair.Out.Player.ShortName}") + (reason == "" ? "" : $" ({reason})"), $"+{pair.Gain:0.0}"));
        }
        return tips;
    }

    public static List<MatchStatRow> GetStatistics(LiveMatchState state)
    {
        static string Count(SquadMatchState squad, Func<PlayerMatchSlot, int> value) => squad.PitchPlayers.Sum(value).ToString();
        string Note(SquadMatchState squad)
        {
            var notes = squad.PitchPlayers.Where(p => p.IsOnPitch && MatchNoteCalculator.HasNote(p))
                .Select(p => MatchNoteCalculator.Calculate(state, squad, p)).ToList();
            return notes.Count == 0 ? "-" : MatchNoteText.Get(notes.Average());
        }
        static string Quota(int goals, int shots) => shots == 0 ? "-" : $"{100.0 * goals / shots:0} %";

        return
        [
            new($"{state.HomePossession * 100:0} %", Tr.T("Possession"), $"{state.AwayPossession * 100:0} %"),
            new(state.HomeShots.ToString(), Tr.T("Chances"), state.AwayShots.ToString()),
            new(state.HomeShotsOnTarget.ToString(), Tr.T("Shots on target"), state.AwayShotsOnTarget.ToString()),
            new(Quota(state.HomeGoals, state.HomeShots), Tr.T("Chances used"), Quota(state.AwayGoals, state.AwayShots)),
            new(Count(state.Home, p => p.YellowCards), Tr.T("Yellow cards"), Count(state.Away, p => p.YellowCards)),
            new(Count(state.Home, p => p.RedCard ? 1 : 0), Tr.T("Red cards"), Count(state.Away, p => p.RedCard ? 1 : 0)),
            new(Note(state.Home), Tr.T("Average note"), Note(state.Away))
        ];
    }

    /// <summary>
    /// Every healthy player on the pitch who has not been talked to in this half, the worst note first.
    /// Who is going to be substituted is left out.
    /// </summary>
    private void ShowTalkPlayers()
    {
        var state = _orchestrator.GetLiveState();
        var squad = _isHome ? state.Home : state.Away;
        int left = Math.Max(0, ManagerInterventionHandler.PlayerTalksPerHalf - squad.PitchPlayers.Count(p => p.LastTalkHalf == state.CurrentHalf));
        TalksText = Tr.F($"SINGLE PLAYER (still {left} in this half)");
        int? chosen = SelectedTalkPlayer?.Player.Id;
        TalkPlayers = squad.PitchPlayers.Where(p => left > 0 && p.IsOnPitch && !p.IsInjured && p.LastTalkHalf != state.CurrentHalf && _planned?.Contains(p.Player.Id) != false)
            .Select(p => (p.Player, Note: MatchNoteCalculator.HasNote(p) ? MatchNoteCalculator.Calculate(state, squad, p) : (double?)null))
            // Without a note at the end
            .OrderBy(p => p.Note ?? double.MaxValue)
            .Select(p => new TalkPlayer(p.Player, p.Note is { } note ? Tr.F($"{p.Player.ShortName}, note {MatchNoteText.Get(note)}") : p.Player.ShortName)).ToList();
        SelectedTalkPlayer = TalkPlayers.FirstOrDefault(p => p.Player.Id == chosen);
    }

    [RelayCommand]
    private void ShowTab(MatchTeamTab tab) => Tab = tab;

    [RelayCommand]
    private void TalkToPlayer(PlayerTalkType talk)
    {
        if (SelectedTalkPlayer == null)
        {
            Message = Tr.T("Choose a player first.");
            return;
        }
        var (success, text) = _orchestrator.ApplyPlayerTalk(_isHome, SelectedTalkPlayer.Player, talk);
        if (success)
        {
            ShowTalkPlayers();
            _onChanged();
        }
        Message = text;
    }

    /// <summary>Changes one setting of the running match, the saved tactics stay as they are.</summary>
    private void ChangeTactics(string text, Action<TacticSettings> change)
    {
        if (_isRefreshing) return;
        var state = _orchestrator.GetLiveState();
        var tactics = (_isHome ? state.Home : state.Away).Tactics.Clone();
        change(tactics);
        _orchestrator.ChangeTactics(_isHome, tactics, text);
        Message = text;
        _onChanged();
    }

    private void ChangeSwitch(string name, bool isOn, Action<TacticSettings> change) =>
        ChangeTactics($"{name}: {(isOn ? Tr.T("on") : Tr.T("off"))}", change);

    partial void OnSelectedCommitmentChanged(MatchTacticOption<Commitment>? value)
    {
        if (value != null) ChangeTactics(Tr.F($"Commitment: {value.Text}"), t => t.Commitment = value.Value);
    }

    partial void OnIsPressingChanged(bool value) => ChangeSwitch(Tr.T("Pressing"), value, t => t.Pressing = value);
    partial void OnIsOffsideTrapChanged(bool value) => ChangeSwitch(Tr.T("Offside trap"), value, t => t.OffsideTrap = value);
    partial void OnIsSweeperKeeperChanged(bool value) => ChangeSwitch(Tr.T("Sweeper keeper"), value, t => t.SweeperKeeper = value);
    partial void OnIsDirtyTricksChanged(bool value) => ChangeSwitch(Tr.T("Dirty tricks"), value, t => t.DirtyTricks = value);

    private void ChangeSide(string name, bool isOn, AttackSide side)
    {
        if (_isRefreshing) return;
        ChangeSwitch(name, isOn, t => t.AttackSide = TacticEffects.ToggleSide(t.AttackSide, side, isOn));
        // The wings replace a single side and the other way round
        _isRefreshing = true;
        var state = _orchestrator.GetLiveState();
        ShowSides((_isHome ? state.Home : state.Away).Tactics.AttackSide);
        _isRefreshing = false;
    }

    private void ShowSides(AttackSide side) => (IsWingPlay, IsLeftSide, IsRightSide, IsMiddle) =
        (side.HasFlag(AttackSide.Wings), side.HasFlag(AttackSide.Left), side.HasFlag(AttackSide.Right), side.HasFlag(AttackSide.Middle));

    partial void OnIsWingPlayChanged(bool value) => ChangeSide(Tr.T("Attack over the wings"), value, AttackSide.Wings);
    partial void OnIsLeftSideChanged(bool value) => ChangeSide(Tr.T("Attack on the left"), value, AttackSide.Left);
    partial void OnIsRightSideChanged(bool value) => ChangeSide(Tr.T("Attack on the right"), value, AttackSide.Right);
    partial void OnIsMiddleChanged(bool value) => ChangeSide(Tr.T("Attack through the middle"), value, AttackSide.Middle);

    partial void OnSelectedHardnessChanged(MatchTacticOption<Hardness>? value)
    {
        if (value != null) ChangeTactics(Tr.F($"Hardness: {value.Text}"), t => t.Hardness = value.Value);
    }

    partial void OnSelectedTimeWastingChanged(MatchTacticOption<TimeWasting>? value)
    {
        if (value != null) ChangeTactics(Tr.F($"Time wasting: {value.Text}"), t => t.TimeWasting = value.Value);
    }

    partial void OnPassingLengthChanged(int value) => ChangeTactics(Tr.F($"Passing length: {value}"), t => t.PassingLength = value);
    partial void OnPassingRiskChanged(int value) => ChangeTactics(Tr.F($"Passing risk: {value}"), t => t.PassingRisk = value);
    partial void OnPositionalDisciplineChanged(int value) => ChangeTactics(Tr.F($"Discipline: {value}"), t => t.PositionalDiscipline = value);

    private static string GetTalkHint(TeamTalkType talk) => talk switch
    {
        TeamTalkType.Encourage     => Tr.T("Good when you are behind."),
        TeamTalkType.Praise        => Tr.T("Good when the team plays well."),
        TeamTalkType.Motivate      => Tr.T("Good in a close match."),
        TeamTalkType.Calm          => Tr.T("Good with a narrow lead or when the opponent presses."),
        TeamTalkType.Criticize     => Tr.T("Only good when the team plays badly and is not in front."),
        TeamTalkType.Demand        => Tr.T("Good when more is possible than the score says."),
        TeamTalkType.Explain       => Tr.T("Never wrong, never brilliant."),
        TeamTalkType.WakeUp        => Tr.T("Good when the opponent has more chances."),
        TeamTalkType.Warn          => Tr.T("Good with a clear lead."),
        TeamTalkType.Honour        => Tr.T("Good when you are far behind."),
        TeamTalkType.Joke          => Tr.T("Good with a lead, bad when you are behind."),
        TeamTalkType.CaptainSpeaks => Tr.T("Depends on whether there is a leader on the pitch."),
        _                          => ""
    };

    private bool CanGiveTeamTalk() => IsTeamTalkAvailable;

    [RelayCommand(CanExecute = nameof(CanGiveTeamTalk))]
    private void GiveTeamTalk(TeamTalkType talk)
    {
        var (success, reason) = _orchestrator.ApplyTeamTalk(_isHome, talk);
        if (success)
        {
            IsTeamTalkAvailable = false;
            _onChanged();
        }
        Message = reason ?? Tr.T("Not possible.");
    }

    partial void OnSelectedPlayStyleChanged(MatchTacticOption<PlayStyle>? value)
    {
        if (_isRefreshing || value == null) return;
        _orchestrator.ChangePlayStyle(_isHome, value.Value);
        Message = Tr.F($"Play style: {value.Text}");
        _onChanged();
    }

    partial void OnSelectedSpecialTacticChanged(MatchTacticOption<SpecialTactic>? value)
    {
        if (_isRefreshing || value == null) return;
        _orchestrator.ChangeSpecialTactic(_isHome, value.Value);
        Message = Tr.F($"Special tactic: {value.Text}");
        _onChanged();
    }

    private static List<MatchTacticOption<T>> BuildOptions<T>(string resourcePrefix) where T : struct, Enum =>
        Enum.GetValues<T>()
            .Select(v => new MatchTacticOption<T>(v,
                Strings.ResourceManager.GetString(resourcePrefix + v, Strings.Culture) ?? v.ToString()))
            .ToList();
}
