using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

/// <summary>Code null = Europe.</summary>
public record CupCountry(string? Code, string Name)
{
    public override string ToString() => Name;
}

public record CupRow(CupRules Rules, string Name, string State);

public record CupRoundRow(CupRoundRules Rules, string Name, string Dates, string Size);

/// <summary>Places of a country in a European cup. Code null = clubs from the leagues in the background.</summary>
public partial class CupPlaceRow(CupRules rules, bool hasSides, string? code, string name, Action onChanged) : ObservableObject
{
    public string Name => name;
    public bool HasQualifying => rules.Qualifying != null;

    public decimal? Direct
    {
        get => code == null ? rules.GetPlaces(hasSides).SideDirect : rules.GetPlaces(hasSides).Direct.GetValueOrDefault(code);
        set
        {
            if (value is not { } v || v == Direct) return;
            if (code != null) SetPlaces(rules.GetPlaces(hasSides).Direct, (int)v);
            else if (hasSides) rules.WithSideLeagues!.SideTeams = (int)v;
            else rules.SideTeams = (int)v;
            OnPropertyChanged();
            onChanged();
        }
    }

    public decimal? Qualifying
    {
        get => code == null ? rules.GetPlaces(hasSides).SideQualifying : rules.GetPlaces(hasSides).Qualifying.GetValueOrDefault(code);
        set
        {
            if (value is not { } v || v == Qualifying || !HasQualifying) return;
            if (code != null) SetPlaces(rules.GetPlaces(hasSides).Qualifying, (int)v);
            else if (hasSides) rules.WithSideLeagues!.QualifyingSideTeams = (int)v;
            else rules.Qualifying!.SideTeams = (int)v;
            OnPropertyChanged();
            onChanged();
        }
    }

    // A country with 0 places would still be needed for the cup
    private void SetPlaces(Dictionary<string, int> places, int count)
    {
        if (count == 0) places.Remove(code!);
        else places[code!] = count;
    }
}

/// <summary>Teams of a division that join in a round.</summary>
public class CupEntryRow(CupEntry entry, Action onChanged)
{
    public CupEntry Entry => entry;

    public decimal? Tier { get => entry.Tier; set => Change(value, entry.Tier, v => entry.Tier = v); }
    public decimal? From { get => entry.From; set => Change(value, entry.From, v => entry.From = v); }
    public decimal? To { get => entry.To; set => Change(value, entry.To, v => entry.To = v); }

    private void Change(decimal? value, int old, Action<int> set)
    {
        if (value is not { } v || (int)v == old) return;
        set((int)v);
        onChanged();
    }
}

/// <summary>Name, rounds, dates and teams of the cups of one database.</summary>
public partial class CupEditViewModel : ViewModelBase
{
    public const int MaxRounds = 10;
    private const int MaxEntries = 6;
    // The first season of a new game, only to show a date
    private const int ShownYear = 2025;
    private static CultureInfo Culture => Strings.Culture ?? CultureInfo.CurrentUICulture;
    // The leagues only play on these days
    private static readonly DayOfWeek[] PlayDays = [DayOfWeek.Wednesday, DayOfWeek.Saturday];
    // In the order of a season
    private static readonly int[] MonthOrder = [7, 8, 9, 10, 11, 12, 1, 2, 3, 4, 5, 6];

    private readonly WorldEditor _editor;
    private readonly Action _onChanged;
    private bool _isLoading;

    public List<CupCountry> Countries { get; }
    [ObservableProperty] private CupCountry? _selectedCountry;
    [ObservableProperty] private List<CupRow> _cups = [];
    [ObservableProperty] private CupRow? _selectedCup;
    [ObservableProperty] private List<CupRoundRow> _rounds = [];
    [ObservableProperty] private CupRoundRow? _selectedRound;
    [ObservableProperty] private List<CupPlaceRow> _places = [];
    [ObservableProperty] private List<CupEntryRow> _entries = [];
    [ObservableProperty] private List<string> _problems = [];
    [ObservableProperty] private string _infoText = string.Empty;

    public List<string> Months { get; } = MonthOrder.Select(m => Culture.DateTimeFormat.GetMonthName(m)).ToList();
    public List<string> Days { get; } = PlayDays.Select(d => Culture.DateTimeFormat.GetDayName(d)).ToList();

    public CupEditViewModel(WorldEditor editor, Action onChanged)
    {
        (_editor, _onChanged) = (editor, onChanged);
        // Only countries that really play
        var names = editor.Leagues.Where(l => l.Rules != null && l.Country?.Code != null).GroupBy(l => l.Country!.Code!).ToDictionary(g => g.Key, g => g.First().Country!.Name);
        Countries = names.Keys
            .Select(code => new CupCountry(code, names[code])).OrderBy(c => c.Name).Prepend(new CupCountry(null, Tr.T("Europe"))).ToList();
        SelectedCountry = Countries[0];
    }

    private CupRules? Rules => SelectedCup?.Rules;
    private CupRoundRules? Round => SelectedRound?.Rules;
    private bool HasSides => _editor.CupChecker.HasSideLeagues;

    public bool HasProblems => Problems.Count > 0;
    public bool IsEuropean => Rules is { Country: null, Supercup.Count: 0 };
    public bool IsNational => Rules is { Country: not null, Supercup.Count: 0 };
    public bool IsSupercup => Rules?.Supercup.Count > 0;
    public bool HasRound => Round != null;
    public bool IsChanged => Rules != null && !IsOwn && !_editor.IsStandard(Rules);
    public bool IsOwn => Rules != null && _editor.IsOwn(Rules);
    public bool CanAddCup => SelectedCountry != null;

    /// <summary>Shows a country, for example the one of the selected league.</summary>
    public void Show(string? code) => SelectedCountry = Countries.FirstOrDefault(c => c.Code == code) ?? SelectedCountry;

    /// <summary>Reads everything again, the leagues can have changed.</summary>
    public void Refresh()
    {
        ShowCups(Rules);
        ShowRounds(Round);
        ShowProblems();
    }

    partial void OnSelectedCountryChanged(CupCountry? value)
    {
        ShowCups(null);
        SelectedCup = Cups.FirstOrDefault();
        // Not every country has a cup
        if (SelectedCup == null) OnSelectedCupChanged(null);
        OnPropertyChanged(nameof(CanAddCup));
        ShowProblems();
    }

    private void ShowCups(CupRules? selected)
    {
        _isLoading = true;
        Cups = _editor.Cups.Cups.Where(c => c.Country == SelectedCountry?.Code)
            .Select(c => new CupRow(c, c.Name, c.IsOff ? Tr.T("not played") : _editor.IsOwn(c) || _editor.IsStandard(c) ? "" : Tr.T("changed"))).ToList();
        SelectedCup = Cups.FirstOrDefault(c => c.Rules == selected);
        _isLoading = false;
        OnPropertyChanged(nameof(IsChanged));
    }

    partial void OnSelectedCupChanged(CupRow? value)
    {
        if (_isLoading) return;
        _isRemoveAsked = false;
        OnPropertyChanged(nameof(RemoveCupText));
        ShowRounds(null);
        ShowPlaces();
        foreach (string name in new[] { nameof(CupName), nameof(IsPlayed), nameof(HasExtraTime), nameof(IsLowerTierHome), nameof(IsEuropean), nameof(IsNational), nameof(IsSupercup), nameof(IsChanged), nameof(IsOwn), nameof(InfoText) })
            OnPropertyChanged(name);
        AddRoundCommand.NotifyCanExecuteChanged();
    }

    private void ShowPlaces()
    {
        if (Rules == null || !IsEuropean)
        {
            Places = [];
            return;
        }
        bool hasSides = HasSides;
        // Also countries without a place yet
        var rows = Countries.Where(c => c.Code != null && _editor.Cups.Cups.Any(e => e is { Country: null, Supercup.Count: 0 }
                && (e.Places.ContainsKey(c.Code) || e.WithSideLeagues?.Places.ContainsKey(c.Code) == true)))
            .Select(c => new CupPlaceRow(Rules, hasSides, c.Code, c.Name, Changed)).ToList();
        if (hasSides) rows.Add(new CupPlaceRow(Rules, true, null, Tr.T("Other countries"), Changed));
        Places = rows;
    }

    private void ShowRounds(CupRoundRules? selected)
    {
        var rules = Rules;
        _isLoading = true;
        if (rules == null) (Rounds, InfoText) = ([], "");
        else
        {
            var checker = _editor.CupChecker;
            var sizes = checker.GetSizes(rules);
            Rounds = rules.GetRounds(checker.HasSideLeagues).Select((r, i) => new CupRoundRow(r, Tr.T(r.Name),
                string.Join(" / ", r.Dates.Select(d => d.GetDate(ShownYear).ToString("ddd, dd.MM.", Culture))), GetSizeText(sizes[i]))).ToList();
            InfoText = GetInfoText(rules, checker);
        }
        SelectedRound = Rounds.FirstOrDefault(r => r.Rules == selected) ?? Rounds.FirstOrDefault();
        _isLoading = false;
        if (selected == null || SelectedRound?.Rules != selected) ShowRound();
    }

    private static string GetSizeText((int Teams, int Matches) size)
    {
        if (size.Teams < 2) return "-";
        int byes = size.Teams - 2 * size.Matches;
        return byes > 0 ? Tr.F($"{size.Teams} teams, {byes} without a match") : Tr.F($"{size.Teams} teams");
    }

    private string GetInfoText(CupRules rules, CupChecker checker)
    {
        if (IsSupercup) return rules.Country == null ? Tr.T("The winners of the last season play. It starts in the second season.")
            : rules.Rounds.Count == 1 ? Tr.T("Champion against cup winner.") : Tr.T("The two best teams of the league and both finalists of the cup.");
        if (rules.Country != null) return "";
        var (phase, qualifying) = checker.GetTeams(rules);
        return qualifying > 0 ? Tr.F($"{phase} teams in the league phase, {qualifying} in the qualification. Losers of a better cup are part of it.")
            : Tr.F($"{phase} teams in the league phase. Losers of a better cup are part of it.");
    }

    partial void OnSelectedRoundChanged(CupRoundRow? value)
    {
        if (!_isLoading) ShowRound();
    }

    private void ShowRound()
    {
        ShowEntries();
        foreach (string name in new[] { nameof(HasRound), nameof(RoundName), nameof(Month1), nameof(Week1), nameof(Day1), nameof(Month2), nameof(Week2), nameof(Day2),
                     nameof(HasSecondMatch), nameof(IsNeutral), nameof(IsSeeded), nameof(HasRoundExtraTime) }) OnPropertyChanged(name);
        AddRoundCommand.NotifyCanExecuteChanged();
        RemoveRoundCommand.NotifyCanExecuteChanged();
        AddEntryCommand.NotifyCanExecuteChanged();
    }

    private void ShowEntries() => Entries = IsNational && Round != null ? Round.Entries.Select(e => new CupEntryRow(e, Changed)).ToList() : [];

    private void ShowProblems()
    {
        Problems = _editor.GetProblems();
        OnPropertyChanged(nameof(HasProblems));
    }

    /// <summary>Only the lists, the fields must not lose the cursor.</summary>
    private void Changed()
    {
        if (_isLoading) return;
        Refresh();
        _onChanged();
    }

    // --- Cup ---

    public string CupName
    {
        get => Rules?.Name ?? "";
        set
        {
            if (Rules == null || string.IsNullOrWhiteSpace(value) || value.Trim() == Rules.Name) return;
            Rules.Name = value.Trim();
            Changed();
            OnPropertyChanged();
        }
    }
    public bool IsPlayed
    {
        get => Rules is { IsOff: false };
        set
        {
            if (Rules == null || value == IsPlayed) return;
            Rules.IsOff = !value;
            Changed();
            // The number of clubs from the background can be enough now
            ShowPlaces();
            OnPropertyChanged();
        }
    }
    public bool HasExtraTime
    {
        get => Rules?.ExtraTime ?? false;
        set
        {
            if (Rules == null || value == Rules.ExtraTime) return;
            Rules.ExtraTime = value;
            Changed();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasRoundExtraTime));
        }
    }
    public bool IsLowerTierHome
    {
        get => Rules?.LowerTierHome ?? false;
        set
        {
            if (Rules == null || value == Rules.LowerTierHome) return;
            Rules.LowerTierHome = value;
            Changed();
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void ResetCup()
    {
        if (Rules == null) return;
        var rules = _editor.ResetCup(Rules);
        ShowCups(null);
        SelectedCup = Cups.First(c => c.Rules == rules);
        ShowProblems();
        _onChanged();
    }

    [RelayCommand]
    private void AddCup()
    {
        if (SelectedCountry is not { } country) return;
        ShowOtherCup(_editor.AddCup(country.Code, Tr.T("New cup")));
    }

    /// <summary>Only own cups. The first click asks.</summary>
    [RelayCommand]
    private void RemoveCup()
    {
        if (Rules == null || !IsOwn) return;
        if (!_isRemoveAsked)
        {
            _isRemoveAsked = true;
            OnPropertyChanged(nameof(RemoveCupText));
            return;
        }
        _editor.RemoveCup(Rules);
        ShowOtherCup(_editor.Cups.Cups.FirstOrDefault(c => c.Country == SelectedCountry?.Code));
    }

    /// <summary>All teams from the first round, with as many rounds as they need.</summary>
    [RelayCommand]
    private void FixCup()
    {
        if (Rules == null || !IsNational) return;
        _editor.FixCup(Rules);
        ShowOtherCup(Rules);
    }

    private void ShowOtherCup(CupRules? rules)
    {
        ShowCups(null);
        SelectedCup = Cups.FirstOrDefault(c => c.Rules == rules);
        if (SelectedCup == null) OnSelectedCupChanged(null);
        ShowProblems();
        _onChanged();
    }

    private bool _isRemoveAsked;
    public string RemoveCupText => _isRemoveAsked ? Tr.T("Really delete?") : Tr.T("Delete cup");

    // --- Rounds ---

    private bool CanAddRound() => IsNational && Rounds.Count < MaxRounds;
    private bool CanRemoveRound() => IsNational && Rounds.Count > 1 && Round != null;

    /// <summary>In front of the selected round.</summary>
    [RelayCommand(CanExecute = nameof(CanAddRound))]
    private void AddRound()
    {
        if (Rules == null) return;
        int index = Math.Max(0, Round == null ? 0 : Rules.Rounds.IndexOf(Round));
        var date = Rules.Rounds.Count > index && Rules.Rounds[index].Dates.Count > 0 ? Rules.Rounds[index].Dates[0] : new CupDate { Month = 8, Week = 2 };
        var round = new CupRoundRules { Name = Tr.T("New round"), Dates = [GetEarlier(date)] };
        Rules.Rounds.Insert(index, round);
        ShowNewRound(round);
    }

    // Two weeks before, but not before the season
    private static CupDate GetEarlier(CupDate date)
    {
        int month = Array.IndexOf(MonthOrder, date.Month), slot = Math.Max(0, month * 4 + date.Week - 1 - 2);
        return new CupDate { Month = MonthOrder[slot / 4], Week = slot % 4 + 1, Day = date.Day };
    }

    [RelayCommand(CanExecute = nameof(CanRemoveRound))]
    private void RemoveRound()
    {
        if (Rules == null || Round == null) return;
        int index = Rules.Rounds.IndexOf(Round);
        Rules.Rounds.RemoveAt(index);
        ShowNewRound(Rules.Rounds[Math.Min(index, Rules.Rounds.Count - 1)]);
    }

    private void ShowNewRound(CupRoundRules round)
    {
        ShowRounds(round);
        ShowRound();
        ShowCups(Rules);
        ShowProblems();
        _onChanged();
    }

    public string RoundName
    {
        get => Round?.Name ?? "";
        set
        {
            if (Round == null || string.IsNullOrWhiteSpace(value) || value.Trim() == Round.Name) return;
            Round.Name = value.Trim();
            Changed();
        }
    }

    private CupDate? First => Round?.Dates.FirstOrDefault();
    private CupDate? Second => Round?.Dates.ElementAtOrDefault(1);

    // -1 comes from the boxes while they are filled
    public int Month1 { get => GetMonth(First); set => SetDate(First, value, GetMonth, (d, v) => d.Month = MonthOrder[v]); }
    public int Week1 { get => GetWeek(First); set => SetDate(First, value, GetWeek, (d, v) => d.Week = v + 1); }
    public int Day1 { get => GetDay(First); set => SetDate(First, value, GetDay, (d, v) => d.Day = PlayDays[v].ToString()); }
    public int Month2 { get => GetMonth(Second); set => SetDate(Second, value, GetMonth, (d, v) => d.Month = MonthOrder[v]); }
    public int Week2 { get => GetWeek(Second); set => SetDate(Second, value, GetWeek, (d, v) => d.Week = v + 1); }
    public int Day2 { get => GetDay(Second); set => SetDate(Second, value, GetDay, (d, v) => d.Day = PlayDays[v].ToString()); }

    private static int GetMonth(CupDate? date) => date == null ? -1 : Array.IndexOf(MonthOrder, date.Month);
    private static int GetWeek(CupDate? date) => (date?.Week ?? 0) - 1;
    private static int GetDay(CupDate? date) => date == null ? -1 : Array.FindIndex(PlayDays, d => d.ToString() == date.Day);

    private void SetDate(CupDate? date, int value, Func<CupDate?, int> get, Action<CupDate, int> set)
    {
        if (date == null || value < 0 || value == get(date)) return;
        set(date, value);
        Changed();
    }

    /// <summary>Home and away. The second match is two weeks later at first.</summary>
    public bool HasSecondMatch
    {
        get => Second != null;
        set
        {
            if (Round == null || First == null || value == HasSecondMatch) return;
            if (value)
            {
                int slot = Math.Min(47, Array.IndexOf(MonthOrder, First.Month) * 4 + First.Week - 1 + 2);
                Round.Dates.Add(new CupDate { Month = MonthOrder[slot / 4], Week = slot % 4 + 1, Day = First.Day });
                Round.Neutral = false;
            }
            else Round.Dates.RemoveAt(1);
            Changed();
            foreach (string name in new[] { nameof(HasSecondMatch), nameof(Month2), nameof(Week2), nameof(Day2), nameof(IsNeutral) }) OnPropertyChanged(name);
        }
    }
    public bool IsNeutral
    {
        get => Round?.Neutral ?? false;
        set
        {
            if (Round == null || value == Round.Neutral) return;
            Round.Neutral = value;
            Changed();
        }
    }
    public bool IsSeeded
    {
        get => Round?.Seeded ?? false;
        set
        {
            if (Round == null || value == Round.Seeded) return;
            Round.Seeded = value;
            Changed();
        }
    }
    public bool HasRoundExtraTime
    {
        get => Round?.ExtraTime ?? HasExtraTime;
        set
        {
            if (Round == null || Rules == null || value == HasRoundExtraTime) return;
            Round.ExtraTime = value == Rules.ExtraTime ? null : value;
            Changed();
        }
    }

    // --- Teams that join ---

    private bool CanAddEntry() => IsNational && Round is { Entries.Count: < MaxEntries };

    [RelayCommand(CanExecute = nameof(CanAddEntry))]
    private void AddEntry()
    {
        if (Round == null || Rules == null) return;
        // The first division that is not there yet
        var used = Rules.Rounds.SelectMany(r => r.Entries).Select(e => e.Tier).ToHashSet();
        var tiers = _editor.Leagues.Where(l => l.Rules != null && l.Country?.Code == Rules.Country).Select(l => l.Tier).Distinct().Order().ToList();
        Round.Entries.Add(new CupEntry { Tier = tiers.FirstOrDefault(t => !used.Contains(t), tiers.LastOrDefault(1)) });
        ShowEntries();
        AddEntryCommand.NotifyCanExecuteChanged();
        Changed();
    }

    [RelayCommand]
    private void RemoveEntry(CupEntryRow? row)
    {
        if (Round == null || row == null) return;
        Round.Entries.Remove(row.Entry);
        ShowEntries();
        AddEntryCommand.NotifyCanExecuteChanged();
        Changed();
    }
}
