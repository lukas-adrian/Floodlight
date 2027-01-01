using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record ReplacedRow(string Name, string Reason, string Substitute);

/// <summary>Player of the probable lineup.</summary>
public record ProbablePlayer(Player Player, string Name, string Details);

/// <summary>One kind of talk with the sentences for this match.</summary>
public partial class TalkOption(KickoffTalkType type, string title, string quote, string hint) : ObservableObject
{
    public KickoffTalkType Type { get; } = type;
    public string Title { get; } = title;
    public List<TalkQuote> Quotes { get; set; } = [new(type, quote)];
    public string Hint { get; } = hint;
    [ObservableProperty] private bool _isSelected;
}

public partial class TalkQuote(KickoffTalkType type, string text) : ObservableObject
{
    public KickoffTalkType Type { get; } = type;
    public string Text { get; } = text;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Null = no bonus.</summary>
public partial class WinBonusOption(WinBonus? bonus, string text) : ObservableObject
{
    public WinBonus? Bonus { get; } = bonus;
    public string Text { get; } = text;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Referee of the match for the screen.</summary>
public record RefereeInfo(string Name, string Stars, List<DetailRow> Facts, string Warning, bool CanReject, string RejectText);

/// <summary>What was chosen for the match of this day. Survives going back to the lineup.</summary>
public class MatchPlan
{
    public DateTime Date { get; init; }
    // Copy of the usual tactics, only for this match
    public TacticSettings Tactics { get; init; } = TacticSettings.CreateDefault();
    public KickoffTalkType? Talk { get; set; }
    // The words of the talk
    public string Quote { get; set; } = "";
    public int BonusLevel { get; set; }
}

/// <summary>Match day in fixed steps: the opponents, the lineup (its own screen), the talk, then the kick-off.</summary>
public partial class PreMatchViewModel : ViewModelBase
{
    private MatchSimulationViewModel? _matchSimulation;

    public MatchSimulationViewModel? MatchSimulation
    {
        get => _matchSimulation;
        set
        {
            if (!SetProperty(ref _matchSimulation, value) || value == null) return;
            OnPropertyChanged(nameof(HomeTeam));
            OnPropertyChanged(nameof(AwayTeam));
            OnPropertyChanged(nameof(IsAwayShirt));
            // Another lineup, another defence
            OnPropertyChanged(nameof(OffsideTrapText));
            HomeTeamName = value.HomeTeamName;
            AwayTeamName = value.AwayTeamName;
            CompetitionText = value.CompetitionText;
        }
    }

    public Team? HomeTeam => MatchSimulation?.HomeSquad.Team;
    public Team? AwayTeam => MatchSimulation?.AwaySquad.Team;
    public bool IsAwayShirt => MatchSimulation?.IsAwayShirt == true;

    [ObservableProperty] private string _homeTeamName = string.Empty;
    [ObservableProperty] private string _awayTeamName = string.Empty;
    // Cup and round or the matchday
    [ObservableProperty] private string _competitionText = string.Empty;

    // Second step of this screen, the lineup is between them
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreview))]
    private bool _isTalk;
    public bool IsPreview => !IsTalk;

    [RelayCommand]
    private void ShowPreview() => IsTalk = false;

    // Injured and banned players who were taken out of the lineup, with their substitutes
    public ObservableCollection<ReplacedRow> Replaced { get; } = new();
    public bool HasReplaced => Replaced.Count > 0;

    public void SetUnavailable(List<UnavailablePlayer> players)
    {
        Replaced.Clear();
        // The bench is less important
        foreach (var player in players.OrderByDescending(p => p.IsOnPitch))
            Replaced.Add(new ReplacedRow(player.Player.ShortName, player.Reason,
                player.IsOnPitch ? Tr.T("still in the lineup") : Tr.T("still on the bench")));
        OnPropertyChanged(nameof(HasReplaced));
    }

    [ObservableProperty] private RefereeInfo? _referee;
    public Action? OnRejectReferee { get; init; }

    [RelayCommand]
    private void RejectReferee() => OnRejectReferee?.Invoke();

    // Visitors, weather, tickets
    public List<DetailRow> Facts { get; init; } = new();
    public List<CompareRow> Rows { get; init; } = new();
    public List<FormRow> HomeForm { get; init; } = new();
    public List<FormRow> AwayForm { get; init; } = new();
    public bool HasForm => HomeForm.Count + AwayForm.Count > 0;

    public OpponentPreview? Opponent { get; init; }

    // Attack first, goalkeeper last
    public List<List<ProbablePlayer>> ProbableLines { get; init; } = new();
    public string ProbableTitle { get; init; } = "";

    // --- Talk ---

    public List<TalkOption> Talks { get; } =
    [
        new(KickoffTalkType.Calm, Tr.T("Stay calm"), Tr.T("We play our game. Nothing else."), Tr.T("Good when a lot is at stake.")),
        new(KickoffTalkType.Encourage, Tr.T("Encourage"), Tr.T("They only have two legs as well!"), Tr.T("Good against stronger opponents.")),
        new(KickoffTalkType.Pressure, Tr.T("Pressure"), Tr.T("Anything but a win is a disgrace."), Tr.T("Good against weaker opponents.")),
        new(KickoffTalkType.Anger, Tr.T("Anger"), Tr.T("What was that in the last matches?!"), Tr.T("Good after defeats, bad when things go well.")),
        new(KickoffTalkType.Fun, Tr.T("Fun"), Tr.T("The last one in the showers buys the drinks."), Tr.T("Good when things go well.")),
        new(KickoffTalkType.Trust, Tr.T("Show trust"), Tr.T("I would choose the same eleven again."), Tr.T("Good after defeats.")),
        new(KickoffTalkType.Pride, Tr.T("Play for the fans"), Tr.T("Listen. They all came because of you."), Tr.T("Good in derbies and at home.")),
        new(KickoffTalkType.Facts, Tr.T("Explain the plan"), Tr.T("You know the plan. Stick to it."), Tr.T("Never wrong, never brilliant. Best against equal opponents.")),
        new(KickoffTalkType.Warn, Tr.T("Do not underestimate them"), Tr.T("Whoever thinks this is easy stays here."), Tr.T("Good against weaker opponents when things go well.")),
        new(KickoffTalkType.Captain, Tr.T("Let the captain speak"), Tr.T("Today the captain has the floor."), Tr.T("Depends on the character of the captain.")),
        new(KickoffTalkType.Fight, Tr.T("Fight"), Tr.T("Whoever wants it more wins today."), Tr.T("Good against equal opponents and in derbies.")),
        new(KickoffTalkType.Revenge, Tr.T("Settle the score"), Tr.T("They have beaten us. Today we pay it back."), Tr.T("Good because the last match against them was lost."))
    ];

    // Without the ones that make no sense today
    [ObservableProperty] private List<TalkOption> _visibleTalks = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSilent))]
    private TalkOption? _selectedTalk;
    public bool IsSilent => SelectedTalk == null;

    /// <summary>Other words for every match. Without sentences the usual one stays.</summary>
    public void SetQuotes(Func<KickoffTalkType, List<string>> pick, bool lostLast)
    {
        foreach (var talk in Talks)
            if (pick(talk.Type) is { Count: > 0 } quotes) talk.Quotes = quotes.Select(q => new TalkQuote(talk.Type, q)).ToList();
        VisibleTalks = Talks.Where(t => t.Type != KickoffTalkType.Revenge || lostLast).ToList();
        ShowTalkChoice();
    }

    private void ShowTalkChoice()
    {
        foreach (var talk in Talks)
        {
            talk.IsSelected = talk.Type == Plan.Talk;
            foreach (var quote in talk.Quotes) quote.IsSelected = talk.IsSelected && quote.Text == Plan.Quote;
        }
        SelectedTalk = Talks.Find(t => t.IsSelected);
    }

    public List<WinBonusOption> Bonuses { get; init; } = new();
    public MatchPlan Plan { get; }

    public List<EnumChoice<PlayStyle>> PlayStyles { get; } = Choices<PlayStyle>();
    public List<EnumChoice<Hardness>> Hardnesses { get; } = Choices<Hardness>();
    public List<EnumChoice<Commitment>> Commitments { get; } = Choices<Commitment>();
    public List<EnumChoice<SpecialTactic>> SpecialTactics { get; } = Choices<SpecialTactic>();
    public List<EnumChoice<AttackSide>> AttackSides { get; } = Choices<AttackSide>();

    private static List<EnumChoice<T>> Choices<T>() where T : struct, Enum => Enum.GetValues<T>().Select(v => new EnumChoice<T>(v)).ToList();

    public EnumChoice<PlayStyle>? PlayStyle
    {
        get => new(Plan.Tactics.PlayStyle);
        set { if (value != null) Plan.Tactics.PlayStyle = value.Value; }
    }
    public EnumChoice<Hardness>? Hardness
    {
        get => new(Plan.Tactics.Hardness);
        set { if (value != null) Plan.Tactics.Hardness = value.Value; }
    }
    public EnumChoice<Commitment>? Commitment
    {
        get => new(Plan.Tactics.Commitment);
        set { if (value != null) Plan.Tactics.Commitment = value.Value; }
    }
    public EnumChoice<SpecialTactic>? SpecialTactic
    {
        get => new(Plan.Tactics.SpecialTactic);
        set { if (value != null) Plan.Tactics.SpecialTactic = value.Value; }
    }
    // Several sides at once can only be chosen in the usual tactics, then nothing is selected here
    public EnumChoice<AttackSide>? AttackSide
    {
        get => new(Plan.Tactics.AttackSide);
        set { if (value != null) Plan.Tactics.AttackSide = value.Value; }
    }
    public bool Pressing
    {
        get => Plan.Tactics.Pressing;
        set => Plan.Tactics.Pressing = value;
    }
    /// <summary>With the strength of the lineup that is chosen at the moment.</summary>
    public string PressingText
    {
        get
        {
            var squad = new[] { MatchSimulation?.HomeSquad, MatchSimulation?.AwaySquad }.FirstOrDefault(s => s?.Tactics == Plan.Tactics);
            return squad == null ? Tr.T("Pressing") : Tr.F($"Pressing (strength {PressingStrength.GetStrength(SquadGroup.FromMatchSquad(squad)):0} %)");
        }
    }
    public bool OffsideTrap
    {
        get => Plan.Tactics.OffsideTrap;
        set => Plan.Tactics.OffsideTrap = value;
    }

    /// <summary>With the strength of the lineup that is chosen at the moment.</summary>
    public string OffsideTrapText
    {
        get
        {
            var squad = new[] { MatchSimulation?.HomeSquad, MatchSimulation?.AwaySquad }.FirstOrDefault(s => s?.Tactics == Plan.Tactics);
            return squad == null ? Tr.T("Offside trap")
                : Tr.F($"Offside trap (strength {Core.Services.OffsideTrap.GetStrength(SquadGroup.FromMatchSquad(squad), Plan.Tactics):0} %)");
        }
    }

    /// <summary>The tactics can also be changed in their window.</summary>
    public void ShowTactics()
    {
        foreach (string name in new[] { nameof(PlayStyle), nameof(Hardness), nameof(Commitment), nameof(SpecialTactic), nameof(AttackSide), nameof(Pressing),
                     nameof(PressingText), nameof(OffsideTrap), nameof(OffsideTrapText) })
            OnPropertyChanged(name);
    }

    public Action? OnShowTactics { get; init; }
    [RelayCommand] private void ShowAllTactics() => OnShowTactics?.Invoke();

    // The whole match at once, without watching it
    public Action? OnSimulateMatch { get; init; }
    [RelayCommand] private void SimulateMatch() => OnSimulateMatch?.Invoke();

    public ICommand StartMatchCommand { get; }
    public ICommand ChangeLineupCommand { get; }

    public Action? OnStartMatch { get; set; }
    // The lineup is the next step after the opponents and the one before the talk
    public Action? OnChangeLineup { get; set; }

    public PreMatchViewModel(MatchPlan? plan = null)
    {
        Plan = plan ?? new MatchPlan();
        VisibleTalks = Talks;
        ShowTalkChoice();
        StartMatchCommand = new RelayCommand(() => OnStartMatch?.Invoke());
        ChangeLineupCommand = new RelayCommand(() => OnChangeLineup?.Invoke());
    }

    /// <summary>The first sentence is chosen at once. Null = say nothing.</summary>
    [RelayCommand]
    private void ChooseTalk(TalkOption? option)
    {
        if (option != null && Plan.Talk == option.Type) return;
        Plan.Talk = option?.Type;
        Plan.Quote = option?.Quotes[0].Text ?? "";
        ShowTalkChoice();
    }

    [RelayCommand]
    private void ChooseQuote(TalkQuote? quote)
    {
        if (quote == null) return;
        Plan.Talk = quote.Type;
        Plan.Quote = quote.Text;
        ShowTalkChoice();
    }

    [RelayCommand]
    private void ChooseBonus(WinBonusOption? option)
    {
        if (option == null) return;
        Plan.BonusLevel = Bonuses.IndexOf(option);
        ShowBonus();
    }

    public void ShowBonus()
    {
        for (int i = 0; i < Bonuses.Count; i++) Bonuses[i].IsSelected = i == Plan.BonusLevel;
    }

    public WinBonus? SelectedBonus => Bonuses.ElementAtOrDefault(Plan.BonusLevel)?.Bonus;

    /// <summary>
    /// The lineup of the opponent as the scouts expect it. One or two places can be wrong,
    /// but always the same ones when the screen is opened again. scout = -1 to 1, a good one makes fewer mistakes.
    /// </summary>
    public static List<List<ProbablePlayer>> GuessLineup(MatchSquad squad, DateTime date, double scout = 0)
    {
        var random = new Random(date.DayOfYear * 397 + squad.Team.Id);
        var players = squad.Formation.Slots.Select((s, i) => (Position: TacticalZoneMapper.ToPosition(s.Zone), Player: squad.PitchPlayers.ElementAtOrDefault(i))).ToList();
        var bench = squad.BenchPlayers.Where(p => p != null).ToList();
        for (int guess = 0; guess < 2; guess++)
        {
            if (random.NextDouble() < 0.5 + scout * 0.4) continue;
            int index = random.Next(players.Count);
            if (players[index].Player is not { } real || real.Position == Position.GK) continue;
            var other = bench.Where(p => PlayerGenerator.GetGroup(p.Position) == PlayerGenerator.GetGroup(real.Position)).MaxBy(p => p.MainSkill);
            if (other == null) continue;
            players[index] = (players[index].Position, other);
            bench.Remove(other);
        }

        static int GetLine(Position position) => position switch
        {
            Position.ST or Position.LW or Position.RW => 0,
            Position.AM => 1,
            Position.GK => 4,
            Position.CB or Position.LB or Position.RB => 3,
            _ => 2
        };
        static int GetSide(Position position) => position is Position.LB or Position.LM or Position.LW ? 0 : position is Position.RB or Position.RM or Position.RW ? 2 : 1;
        return players.Where(p => p.Player != null).GroupBy(p => GetLine(p.Position)).OrderBy(g => g.Key)
            .Select(g => g.OrderBy(p => GetSide(p.Position))
                .Select(p => new ProbablePlayer(p.Player!, p.Player!.ShortName, $"{Tr.Short(p.Position)}  {p.Player.MainSkill:0.0}")).ToList()).ToList();
    }
}
