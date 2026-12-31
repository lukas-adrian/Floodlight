using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>One post with the person on it. Member is null if it is free.</summary>
public record StaffRow(StaffPost Post, StaffMember? Member, string PostName, string Name, string Stars, string Details, string Effect, string EffectColor,
    bool CanCourse, string CourseText, bool CanExtend, string ExtendText, string DismissText)
{
    public bool IsTaken => Member != null;
}

public record CandidateRow(StaffMember Member, string Name, string Stars, string Details, string Quirk, string Effect, string ButtonText);

/// <summary>Trainers and helpers of the club, a page of the training.</summary>
public partial class StaffViewModel : ViewModelBase
{
    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;
    private static string Grey => StyleTheme.SoftText;

    private readonly GameWorld _gameWorld;
    private DateTime Today => _gameWorld.CurrentDate.Date;

    public StaffManager Manager { get; }

    [ObservableProperty] private List<StaffRow> _rows = [];
    [ObservableProperty] private StaffRow? _selectedRow;
    [ObservableProperty] private string _candidatesTitle = string.Empty;
    [ObservableProperty] private string _postText = string.Empty;
    [ObservableProperty] private List<CandidateRow> _candidates = [];
    [ObservableProperty] private bool _hasNoCandidates;
    [ObservableProperty] private string _costsText = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _messageColor = Good;
    private bool _isRefreshing;
    // Asked once before somebody has to go
    private StaffMember? _asked;

    public bool ExtendsAlone
    {
        get => Manager.Data.ExtendsAlone;
        set
        {
            Manager.Data.ExtendsAlone = value;
            OnPropertyChanged();
        }
    }

    partial void OnSelectedRowChanged(StaffRow? value)
    {
        if (!_isRefreshing) ShowCandidates();
    }

    public StaffViewModel(GameWorld gameWorld, StaffManager manager)
    {
        _gameWorld = gameWorld;
        Manager = manager;
    }

    public void OnActivated()
    {
        Manager.RefreshMarket(Today, Random.Shared);
        (Message, _asked) = (Manager.Rules.Error, null);
        MessageColor = Bad;
        Refresh();
    }

    public static string GetName(StaffPost post) => post switch
    {
        StaffPost.Assistant => Tr.T("Assistant coach"),
        StaffPost.Keeper    => Tr.T("Goalkeeping coach"),
        StaffPost.Fitness   => Tr.T("Fitness coach"),
        StaffPost.Doctor    => Tr.T("Team doctor"),
        StaffPost.Physio    => Tr.T("Physiotherapist"),
        StaffPost.Youth     => Tr.T("Youth coach"),
        _                   => Tr.T("Head scout")
    };

    private static string GetText(StaffPost post) => post switch
    {
        StaffPost.Assistant => Tr.T("All players learn new skills faster in the training. During the match he tells you who has a bad day or is worn out."),
        StaffPost.Keeper    => Tr.T("The goalkeepers learn faster, on top of the assistant coach."),
        StaffPost.Fitness   => Tr.T("More condition from the training, and fewer injuries there."),
        StaffPost.Doctor    => Tr.T("Injured players are back sooner."),
        StaffPost.Physio    => Tr.T("The players recover better every night."),
        StaffPost.Youth     => Tr.T("The juniors in the academy grow faster."),
        _                   => Tr.T("Guesses the lineup of the opponent better and finds stronger juniors.")
    };

    /// <summary>What these stars change compared to a usual person.</summary>
    private string GetEffectText(StaffPost post, double quality)
    {
        if (quality == 0 || Manager.Rules.Posts.FirstOrDefault(p => p.Post == post) is not { } rules) return Tr.T("Usual level");
        double effect = rules.Effect * quality;
        return post switch
        {
            StaffPost.Assistant or StaffPost.Keeper => Tr.F($"Learning {effect:+0.#;-0.#} %"),
            StaffPost.Fitness => Tr.F($"Condition {effect:+0.#;-0.#} %, injuries {-rules.Injuries * quality:+0.#;-0.#} %"),
            StaffPost.Doctor  => Tr.F($"Healing {effect:+0.#;-0.#} %"),
            StaffPost.Physio  => Tr.F($"Freshness {effect:+0.##;-0.##} per night"),
            StaffPost.Youth   => Tr.F($"Juniors {effect:+0.##;-0.##} strength per year"),
            _                 => Tr.F($"New juniors {effect:+0.##;-0.##} strength")
        };
    }

    public static string GetStars(int stars) => new string('★', stars) + new string('☆', 5 - stars);

    private static string Money(long amount) => FinanceViewModel.FormatFull(amount);

    private void Refresh()
    {
        _isRefreshing = true;
        var selected = SelectedRow?.Post;
        Rows = Manager.Rules.Posts.Select(p =>
        {
            double quality = Manager.Data.GetQuality(p.Post);
            string color = quality > 0 ? Good : quality < 0 ? Bad : Grey, effect = GetEffectText(p.Post, quality);
            if (Manager.Data.Get(p.Post) is not { } member)
                return new StaffRow(p.Post, null, GetName(p.Post), Tr.T("Nobody"), "", "", effect, color, false, "", false, "", "");
            string former = member.PlayedUntil != null ? Tr.T("Former player, ") : "";
            string details = former + Tr.F($"{member.GetAge(Today)} years, {Money(member.Wage)} per season until 30 June {member.Until}");
            if (member.CourseUntil is { } end) details = Tr.F($"On a course until {end:dd.MM.yyyy}");
            else if (Manager.IsRetiring(member)) details += Tr.T(", then retires");
            return new StaffRow(p.Post, member, GetName(p.Post), member.Name, GetStars(member.Stars), details, effect, color,
                member.Stars < 5 && member.CourseUntil == null, Tr.F($"Course: {Money(Manager.GetCourseCosts(member))}"),
                Manager.CanExtend(member, Today), Tr.F($"Extend: {Money(Manager.GetExtensionWage(member))}"),
                _asked == member ? Tr.F($"Really? {Money(Manager.GetSeverance(member, Today))}") : Tr.T("Dismiss"));
        }).ToList();
        SelectedRow = Rows.FirstOrDefault(r => r.Post == selected) ?? Rows.FirstOrDefault();
        _isRefreshing = false;
        CostsText = Tr.F($"Wages of all trainers and helpers: {Money(Manager.Data.Members.Sum(m => m.Wage))} per season");
        ShowCandidates();
    }

    private void ShowCandidates()
    {
        if (SelectedRow is not { } row)
        {
            Candidates = [];
            return;
        }
        CandidatesTitle = Tr.F($"Candidates: {row.PostName}");
        PostText = GetText(row.Post);
        Candidates = Manager.Data.Candidates.Where(c => c.Post == row.Post).Select(c => new CandidateRow(c, c.Name, GetStars(c.Stars),
            Tr.F($"{c.GetAge(Today)} years, {Money(c.Wage)} per season"), c.PlayedUntil is { } year ? Tr.F($"Has played for the club until {year}, waits until {c.WaitsUntil:dd.MM.yyyy}.") : Manager.Rules.GetQuirk(c.Quirk), GetEffectText(c.Post, (c.Stars - ClubStaff.UsualStars) / 2.0),
            _asked == c && row.Member != null ? Tr.F($"{row.Member.Name} has to go: {Money(Manager.GetSeverance(row.Member, Today))}") : Tr.T("Hire"))).ToList();
        HasNoCandidates = Candidates.Count == 0;
    }

    private void Finish((bool Success, string Text) result)
    {
        _asked = null;
        (Message, MessageColor) = (result.Text, result.Success ? Good : Bad);
        Refresh();
    }

    private bool Ask(StaffMember member)
    {
        if (_asked == member) return true;
        _asked = member;
        Message = string.Empty;
        Refresh();
        return false;
    }

    [RelayCommand]
    private void Hire(CandidateRow? row)
    {
        if (row == null) return;
        // Nobody has to go if the post is free
        if (Manager.Data.Get(row.Member.Post) != null && !Ask(row.Member)) return;
        Finish(Manager.Hire(row.Member, Today));
    }

    [RelayCommand]
    private void Dismiss(StaffRow? row)
    {
        if (row?.Member is { } member && Ask(member)) Finish(Manager.Dismiss(member, Today));
    }

    [RelayCommand]
    private void Extend(StaffRow? row)
    {
        if (row?.Member is { } member) Finish(Manager.Extend(member, Today));
    }

    [RelayCommand]
    private void StartCourse(StaffRow? row)
    {
        if (row?.Member is { } member) Finish(Manager.StartCourse(member, Today));
    }
}
