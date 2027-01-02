using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;

namespace Floodlight.ViewModels;

/// <summary>One player in the list of the individual training.</summary>
public partial class IndividualRow(Player player, IndividualPlan plan, PlayerTraining training, Action onChanged) : IPlayerRow
{
    public Player Player { get; } = player;
    public string Age { get; init; } = "";
    public string Minutes { get; init; } = "";
    public string PositionText => Tr.Short(Player.Position);
    public string Strength => Player.MainSkill.ToString("0.0");
    public string Condition => Player.Condition.ToString("0");
    public string Freshness => Player.Freshness.ToString("0");
    public string Form => Player.Form.ToString("0");
    public string Motivation => Player.Motivation.ToString("0");
    public string ConditionColor => GetColor(Player.Condition);
    public string FreshnessColor => GetColor(Player.Freshness);
    public IEnumerable<SpecialSkill> Skills => Player.ActiveSkills;

    public string FocusText => training.NewPosition is { } position ? $"{Tr.T("Position")} {Tr.Short(position)}"
        : training.Focus is { } focus ? Tr.Name(focus) : Tr.T("Nothing special");
    public string FocusProgressText => $"{FocusProgress:0} %";
    // For the icon, a position has none
    public SkillType? FocusSkill => training.NewPosition == null ? training.Focus : null;
    public double FocusProgress => training.NewPosition is { } position ? Player.PositionProgress.GetValueOrDefault(position)
        : training.Focus is { } focus ? Player.Skills.FirstOrDefault(s => s.Type == focus)?.Progress ?? 0 : 0;
    public bool HasFocus => training.Focus != null || training.NewPosition != null;

    public string IntensityText => IndividualTrainingViewModel.GetName(training.Intensity);
    public string IntensityColor => IndividualTrainingViewModel.GetColor(training.Intensity);

    // What really happens today
    public string TodayText { get; init; } = "";
    public string TodayTooltip { get; init; } = "";
    public bool IsChanged { get; init; }

    public bool HasExtraShift
    {
        get => training.HasExtraShift;
        set { IndividualTraining.OrderExtraShift(Player, training, value); onChanged(); }
    }

    public bool PlaysWithYouth
    {
        get => training.PlaysWithYouth;
        set { training.PlaysWithYouth = value; onChanged(); }
    }

    private static string GetColor(double value) => value < 30 ? StyleTheme.Bad : value < 50 ? StyleTheme.Warn : StyleTheme.Text;

    [RelayCommand]
    private void NextIntensity()
    {
        training.Intensity = (TrainingIntensity)(((int)training.Intensity + 1) % 4);
        onChanged();
    }

    private static string GetEaseText(double ease) => ease switch
    {
        >= 1    => Tr.T("easy to learn"),
        >= 0.75 => Tr.T("takes a while"),
        >= 0.5  => Tr.T("hard to learn"),
        _       => Tr.T("very hard to learn")
    };

    /// <summary>Everything he can learn, with the progress so far.</summary>
    public List<PlayerMenuEntry> GetFocusEntries()
    {
        void Choose(SkillType? focus, Position? position = null)
        {
            (training.Focus, training.NewPosition) = (focus, position);
            onChanged();
        }

        var entries = IndividualTraining.GetFocusSkills(Player).Select(skill =>
        {
            var known = Player.Skills.FirstOrDefault(s => s.Type == skill);
            string text = Tr.Name(skill);
            if (known?.Level < 0) text = Tr.F($"{text} (weakness)");
            if (known?.Progress >= 1) text += $"  {known.Progress:0} %";
            return new PlayerMenuEntry((skill == training.Focus ? "✓ " : "") + text, () => Choose(skill));
        }).ToList();
        entries.Insert(0, new PlayerMenuEntry((HasFocus ? "" : "✓ ") + Tr.T("Nothing special"), () => Choose(null)));
        // The easiest positions first, a break costs nothing
        if (IndividualTraining.GetNewPositions(Player) is { Count: > 0 } positions)
            entries.Insert(1, new PlayerMenuEntry((training.NewPosition != null ? "✓ " : "") + Tr.T("Learn a new position"), null, positions.Select(position =>
            {
                string text = $"{Tr.Short(position)}  ({GetEaseText(IndividualTraining.GetPositionEase(Player, position))})";
                if (Player.PositionProgress.GetValueOrDefault(position) is >= 1 and var progress) text += $"  {progress:0} %";
                return new PlayerMenuEntry((position == training.NewPosition ? "✓ " : "") + text, () => Choose(null, position));
            }).ToList()));
        // Only three strengths: what does he forget for another one
        if (IndividualTraining.GetForgotten(plan, Player) is { } forgotten)
            entries.Add(new PlayerMenuEntry(Tr.F($"Forgets for it: {Tr.Name(forgotten.Type)}"), null, Player.Skills.Where(s => s.Level > 0)
                .Select(s => new PlayerMenuEntry((s == forgotten ? "✓ " : "") + Tr.Name(s.Type), () => { training.Forget = s.Type; onChanged(); })).ToList()));
        return entries;
    }
}

/// <summary>Column with a head that sorts the list. Names and positions start at the top, numbers with the highest.</summary>
public partial class TrainingColumn(string head, string name, Func<Player, IComparable> getSort, bool isUpFirst = false) : ObservableObject
{
    public string Head { get; } = head;
    public string Name { get; } = name;
    public Func<Player, IComparable> GetSort { get; } = getSort;
    public bool IsUpFirst { get; } = isUpFirst;
    [ObservableProperty] private string _arrow = "";
}

/// <summary>Intensity after a match by the minutes of the player.</summary>
public record MinuteRule(string Title, string Text, string Color, Func<List<PlayerMenuEntry>> GetEntries);

/// <summary>List of all players with their own intensity, focus, extra shifts and matches with the youth.</summary>
public partial class IndividualTrainingViewModel : ViewModelBase
{
    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly Action _close;
    private IndividualPlan Plan => _gameWorld.TransferState.Training;

    public PagedList<IndividualRow> Rows { get; } = new(20);
    [ObservableProperty] private List<MinuteRule> _rules = [];

    // --- Sorting ---

    public List<TrainingColumn> Columns { get; }
    private TrainingColumn _sorting;
    private bool _isUp;
    // The rows do not jump while the training of the players is changed
    private List<int>? _order;

    [RelayCommand]
    private void Sort(TrainingColumn? column)
    {
        if (column == null) return;
        _isUp = column == _sorting ? !_isUp : column.IsUpFirst;
        _sorting = column;
        _order = null;
        ShowArrow();
        Refresh();
    }

    private void ShowArrow()
    {
        foreach (var column in Columns) column.Arrow = column != _sorting ? "" : _isUp ? "\u25B2" : "\u25BC";
    }

    private List<Player> GetSorted()
    {
        if (_order == null || !_order.ToHashSet().SetEquals(_team.Players.Select(p => p.Id)))
            _order = (_isUp ? _team.Players.OrderBy(_sorting.GetSort) : _team.Players.OrderByDescending(_sorting.GetSort)).ThenByDescending(p => p.MainSkill).Select(p => p.Id).ToList();
        return _team.Players.OrderBy(p => _order.IndexOf(p.Id)).ToList();
    }

    // From the goal to the attack, left before right
    private static readonly Position[] PositionOrder =
    [
        Position.GK, Position.SW, Position.LB, Position.CB, Position.RB, Position.LWB, Position.RWB, Position.DM,
        Position.LM, Position.CM, Position.RM, Position.AM, Position.LW, Position.ST, Position.RW
    ];

    /// <summary>New order when the list is opened.</summary>
    public void Open()
    {
        _order = null;
        Refresh();
    }

    public IndividualTrainingViewModel(Team team, GameWorld gameWorld, Action close)
    {
        Columns =
        [
            new(Tr.T("Name"), Tr.T("Name"), p => p.ShortName, true),
            new(Tr.T("Pos"), Tr.T("Position"), p => Array.IndexOf(PositionOrder, p.Position), true),
            new(Tr.T("Ag"), Tr.T("Age"), p => p.GetAge(gameWorld.CurrentDate.Date), true),
            new(Tr.T("St"), Tr.T("Strength"), p => p.MainSkill),
            new(Tr.T("Co"), Tr.T("Condition"), p => p.Condition),
            new(Tr.T("Fr"), Tr.T("Freshness"), p => p.Freshness),
            new(Tr.T("Fo"), Tr.T("Form (0 to 20, 10 is normal)"), p => p.Form),
            new(Tr.T("Mo"), Tr.T("Motivation (0 to 100)"), p => p.Motivation),
            new(Tr.T("Min"), Tr.T("Minutes in the last match"), p => IndividualTraining.GetMinutes(Plan, p, gameWorld.CurrentDate.Date) ?? -1)
        ];
        (_sorting, _isUp) = (Columns[1], true);
        ShowArrow();
        _team = team;
        _gameWorld = gameWorld;
        _close = close;
        Refresh();
    }

    public static string GetName(TrainingIntensity intensity) => intensity switch
    {
        TrainingIntensity.Easy   => Tr.T("Easy"),
        TrainingIntensity.Medium => Tr.T("Medium"),
        TrainingIntensity.Hard   => Tr.T("Hard"),
        _                        => Tr.T("Build-up")
    };

    public static string GetColor(TrainingIntensity intensity) => intensity switch
    {
        TrainingIntensity.Easy   => StyleTheme.Good,
        TrainingIntensity.Medium => "#2563EB",
        TrainingIntensity.Hard   => StyleTheme.Bad,
        _                        => "#7C3AED"
    };

    public void Refresh()
    {
        var today = _gameWorld.CurrentDate.Date;
        Rows.Set(GetSorted().Select(player =>
        {
            var (intensity, reason) = IndividualTraining.GetIntensity(Plan, player, today);
            bool isInjured = player.InjuryDaysRemaining > 0;
            return new IndividualRow(player, Plan, Plan.Get(player), Refresh)
            {
                Age = player.GetAge(today).ToString(),
                Minutes = IndividualTraining.GetMinutes(Plan, player, today)?.ToString() ?? "-",
                IsChanged = reason != "" || isInjured,
                TodayText = isInjured ? Tr.F($"INJ {player.InjuryDaysRemaining}") : GetName(intensity),
                TodayTooltip = !isInjured ? reason
                    : intensity != TrainingIntensity.Rebuild ? Tr.T("Injured, does not train")
                    : player.InjuryDaysRemaining > IndividualTraining.RebuildDays ? Tr.F($"Injured, build-up starts {IndividualTraining.RebuildDays} days before the end")
                    : Tr.T("Injured, but already in build-up training")
            };
        }));

        Rules =
        [
            CreateRule(Tr.F($"More than {IndividualTraining.FullMinutes} min."), Plan.AfterFullMatch, r => Plan.AfterFullMatch = r),
            CreateRule(Tr.F($"{IndividualTraining.ShortMinutes} to {IndividualTraining.FullMinutes} min."), Plan.AfterHalfMatch, r => Plan.AfterHalfMatch = r),
            CreateRule(Tr.F($"Less than {IndividualTraining.ShortMinutes} min."), Plan.AfterShortMatch, r => Plan.AfterShortMatch = r),
            CreateRule(Tr.T("Did not play"), Plan.WithoutMatch, r => Plan.WithoutMatch = r)
        ];
    }

    private MinuteRule CreateRule(string title, TrainingIntensity? rule, Action<TrainingIntensity?> set)
    {
        PlayerMenuEntry Entry(string text, TrainingIntensity? value) => new((value == rule ? "✓ " : "") + text, () =>
        {
            set(value);
            Refresh();
        });
        return new MinuteRule(title, rule is { } intensity ? GetName(intensity) : Tr.T("No rule"), rule is { } color ? GetColor(color) : StyleTheme.SoftText, () =>
        [
            Entry(Tr.T("No rule"), null),
            .. new[] { TrainingIntensity.Easy, TrainingIntensity.Medium, TrainingIntensity.Hard }.Select(i => Entry(GetName(i), i))
        ]);
    }

    /// <summary>The same intensity for everybody who is not in build-up training.</summary>
    public List<PlayerMenuEntry> GetEntriesForAll() => new[] { TrainingIntensity.Easy, TrainingIntensity.Medium, TrainingIntensity.Hard }
        .Select(i => new PlayerMenuEntry(GetName(i), () =>
        {
            foreach (var training in _team.Players.Select(Plan.Get).Where(t => t.Intensity != TrainingIntensity.Rebuild)) training.Intensity = i;
            Refresh();
        })).ToList();

    [RelayCommand]
    private void Close() => _close();
}
