using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>One article with its pieces and turnover of the season.</summary>
public record ArticleRow(string Name, string Count, string Turnover);

/// <summary>Free tickets, away matches, campaigns and articles, a tab of the stadium. Every change counts at once.</summary>
public partial class FansViewModel : ViewModelBase
{
    private readonly GameWorld _gameWorld;
    private readonly StadiumManager _stadium;
    private readonly CalendarViewModel _calendar;
    private HomeMatch? _next;
    private bool _isRefreshing;

    private FanManager Fans => _stadium.Fans;

    [ObservableProperty] private List<DetailRow> _facts = [];
    [ObservableProperty] private string _moodText = string.Empty;

    [ObservableProperty] private string _matchText = string.Empty;
    [ObservableProperty] private bool _hasMatch;
    [ObservableProperty] private decimal? _freeTickets = 0;
    [ObservableProperty] private decimal _maxFreeTickets;
    [ObservableProperty] private List<DetailRow> _matchFacts = [];

    [ObservableProperty] private decimal? _awaySubsidy = 0;
    [ObservableProperty] private decimal _maxSubsidy;
    [ObservableProperty] private List<DetailRow> _awayFacts = [];

    public List<TermOption> RecruitingOptions { get; }
    [ObservableProperty] private List<DetailRow> _recruitingFacts = [];

    partial void OnFreeTicketsChanged(decimal? value)
    {
        if (_isRefreshing || _next == null) return;
        Fans.SetFreeTickets((int)(value ?? 0), _next.Date);
        ShowMatch();
    }

    partial void OnAwaySubsidyChanged(decimal? value)
    {
        if (_isRefreshing) return;
        Fans.Data.AwaySubsidy = (int)Math.Clamp(value ?? 0, 0, MaxSubsidy);
        ShowAway();
    }

    // --- Articles ---

    public List<TermOption> PriceOptions { get; }
    [ObservableProperty] private List<ArticleRow> _articles = [];
    [ObservableProperty] private List<DetailRow> _shirts = [];
    [ObservableProperty] private List<DetailRow> _shopFacts = [];
    public bool HasNoArticles => Articles.Count == 0;

    private void ShowArticles()
    {
        var shop = _stadium.Shop;
        foreach (var option in PriceOptions) option.IsSelected = option.Length == (int)shop.Data.Prices;
        Articles = shop.Rules.Articles.Where(a => shop.Data.Sold.ContainsKey(a.Id)).Select(a => (Article: a, Count: shop.Data.Sold[a.Id])).OrderByDescending(a => a.Count * a.Article.Price)
            .Select(a => new ArticleRow(a.Article.Name, a.Count.ToString("N0"), FinanceViewModel.FormatFull((long)(a.Count * a.Article.Price)))).ToList();
        OnPropertyChanged(nameof(HasNoArticles));
        Shirts = shop.Data.Shirts.OrderByDescending(s => s.Value).Where(s => _gameWorld.Players.ContainsKey(s.Key)).Take(5)
            .Select(s => new DetailRow(_gameWorld.Players[s.Key].ShortName, s.Value.ToString("N0"))).ToList();
        List<DetailRow> facts =
        [
            new(Tr.T("Sold in"), _stadium.Stadium.Has(StadiumFeature.FanShop) ? Tr.T("Fan shop") : Tr.T("a stand on match days, a fan shop would bring four times as much")),
            new(Tr.T("Profit this season"), FinanceViewModel.FormatFull((long)shop.Data.Profit))
        ];
        if (shop.Data.LastProfit is { } last) facts.Add(new DetailRow(Tr.T("Profit last season"), FinanceViewModel.FormatFull((long)last)));
        ShopFacts = facts;
    }

    [RelayCommand]
    private void SelectPrices(TermOption? option)
    {
        if (option == null) return;
        _stadium.Shop.Data.Prices = (FanPrices)option.Length;
        ShowArticles();
    }

    public FansViewModel(GameWorld gameWorld, StadiumManager stadium, CalendarViewModel calendar)
    {
        _gameWorld = gameWorld;
        _stadium = stadium;
        _calendar = calendar;
        MeetingDates = new CalendarPopupViewModel(calendar, () => gameWorld.CurrentDate, null, null, calendar.GetEventObstacle,
            day => ShowMeeting(calendar.Plan(CalendarViewModel.FanClubMeeting, day))) { Text = Tr.T("Choose a day") };
        RecruitingOptions =
        [
            new((int)FanRecruiting.None, Tr.T("No campaign")), new((int)FanRecruiting.NextMonth, Tr.T("Once, next month")),
            new((int)FanRecruiting.Always, Tr.T("Every month"))
        ];
        PriceOptions = [new((int)FanPrices.Cheap, Tr.T("Cheap")), new((int)FanPrices.Usual, Tr.T("Usual")), new((int)FanPrices.Expensive, Tr.T("Expensive"))];
    }

    private static string Percent(double value) => $"{value:+0.0;-0.0;0} %";

    public void Refresh()
    {
        _isRefreshing = true;
        double mood = _stadium.Stadium.FanMood;
        MoodText = mood switch
        {
            >= 5  => Tr.T("The fans sing your name in the supermarket."),
            >= 1  => Tr.T("The fans are in a good mood."),
            > -1  => Tr.T("The fans are calm."),
            > -5  => Tr.T("The fans grumble."),
            _     => Tr.T("The fans are angry. Some have turned their scarves inside out.")
        };
        // Complete before it is shown: the page would crash at the next change if a line came later
        List<DetailRow> facts =
        [
            new(Tr.T("Fan base"), _stadium.GetFanBase().ToString("N0")), new(Tr.T("Usual visitors in this division"), _stadium.GetUsualVisitors().ToString("N0")),
            new(Tr.T("Mood of the fans"), Percent(mood)), new(Tr.T("Additional fans"), Percent(Fans.Data.Following)),
            new(Tr.T("Visitors because of both"), Percent((Fans.GetVisitorFactor() - 1) * 100))
        ];

        foreach (int years in new[] { 1, 5, 10 })
            if (_stadium.Stadium.FanHistory.Find(h => h.Year == PlayerMarket.GetSeasonEnd(_gameWorld.CurrentDate) - 1 - years) is { } past)
                facts.Insert(1 + facts.Count(f => f.Name.StartsWith("  ")), new DetailRow("  " + (years == 1 ? Tr.T("one year ago") : Tr.F($"{years} years ago")), past.Fans.ToString("N0")));
        Facts = facts;

        _next = _stadium.GetNextHomeMatches(_gameWorld.CurrentDate).FirstOrDefault();
        HasMatch = _next != null;
        MaxFreeTickets = Fans.GetMaxFreeTickets();
        FreeTickets = _next == null ? 0 : Fans.GetFreeTickets(_next.Date);
        MaxSubsidy = Fans.GetTripPrice();
        AwaySubsidy = Fans.Data.AwaySubsidy;
        _isRefreshing = false;
        ShowMatch();
        ShowAway();
        ShowRecruiting();
        ShowArticles();
        ShowMeeting();
    }

    private void ShowMatch()
    {
        MatchText = _next == null ? Tr.T("There is no home match at the moment.") : Tr.F($"{_next.Date:ddd, dd.MM.yyyy} against {_next.Opponent.Name}");
        if (_next == null) return;
        var visitors = _stadium.GetVisitors(_next.Date, _next.Opponent, _next.IsLeague);
        MatchFacts =
        [
            new(Tr.T("Expected visitors"), Tr.F($"{visitors.Visitors:N0} of {visitors.Capacity:N0}")), new(Tr.T("Tickets"), FinanceViewModel.FormatFull(visitors.Income)),
            new(Tr.T("Mood after the match"), Percent(Fans.GetFreeMood(Fans.GetFreeTickets(_next.Date))))
        ];
    }

    private void ShowAway() => AwayFacts =
    [
        new(Tr.T("Fans who travel"), Fans.GetTravellers().ToString("N0")), new(Tr.T("Costs per away match"), FinanceViewModel.FormatFull(Fans.GetAwayCosts())),
        new(Tr.T("Mood per away match"), Percent(Fans.GetAwayMood()))
    ];

    private void ShowRecruiting()
    {
        foreach (var option in RecruitingOptions) option.IsSelected = option.Length == (int)Fans.Data.Recruiting;
        RecruitingFacts =
        [
            new(Tr.T("Next campaign"), FinanceViewModel.FormatFull(Fans.GetCampaignCosts())), new(Tr.T("The one after that"), FinanceViewModel.FormatFull(Fans.GetCampaignCosts(1))),
            new(Tr.T("Additional fans"), Percent(Fans.GetCampaignEffect()))
        ];
    }

    [RelayCommand]
    private void SelectRecruiting(TermOption? option)
    {
        if (option == null) return;
        Fans.Data.Recruiting = (FanRecruiting)option.Length;
        ShowRecruiting();
    }

    // --- Meeting with the fan club ---

    // Folds out, a click on a free day enters the meeting
    public CalendarPopupViewModel MeetingDates { get; }
    [ObservableProperty] private string _meetingText = "";
    [ObservableProperty] private bool _hasMeeting;

    private void ShowMeeting(string obstacle = "")
    {
        var planned = _calendar.GetPlanned(CalendarViewModel.FanClubMeeting);
        HasMeeting = planned != null;
        MeetingText = obstacle != "" ? obstacle
            : planned != null ? Tr.F($"Planned for {planned.StartDate:ddd, dd.MM.yyyy}")
            : Tr.F($"Costs: {FinanceViewModel.FormatMoney(_calendar.GetCost(CalendarViewModel.FanClubMeeting))}");
    }

    [RelayCommand]
    private void CancelMeeting()
    {
        if (_calendar.GetPlanned(CalendarViewModel.FanClubMeeting) is { } planned) _calendar.CancelPlanned(planned);
        ShowMeeting();
    }
}
