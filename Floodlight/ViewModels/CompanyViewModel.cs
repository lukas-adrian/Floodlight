using Floodlight.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>Owner or offer. Mood is empty for an offer.</summary>
public record InvestorRow(Investor Investor, string Name, string About, string Details, string Demand, string Mood, string MoodColor, string ButtonText);

/// <summary>Legal form, investors and shares, a tab of the finances.</summary>
public partial class CompanyViewModel : ViewModelBase
{
    public const double CurveWidth = 400;
    public const double CurveHeight = 90;
    private static string Good => StyleTheme.Good;
    private static string Bad => StyleTheme.Bad;
    private static string Grey => StyleTheme.SoftText;

    private readonly Team _team;
    private readonly GameWorld _gameWorld;
    private readonly StadiumManager _stadium;
    private readonly Func<ClubBoard> _getBoard;
    private readonly Action _onChanged;

    private CompanyManager Company => _stadium.Company;
    private ClubCompany Data => Company.Data;
    private DateTime Today => _gameWorld.CurrentDate.Date;

    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private string _messageColor = Good;
    [ObservableProperty] private string _rulesError = string.Empty;

    // Asked once before the club gives something away
    private object? _asked;

    // Legal form
    [ObservableProperty] private string _formName = string.Empty;
    [ObservableProperty] private string _formText = string.Empty;
    [ObservableProperty] private List<DetailRow> _facts = [];
    [ObservableProperty] private bool _hasNextForm;
    [ObservableProperty] private string _nextFormName = string.Empty;
    [ObservableProperty] private string _nextFormText = string.Empty;
    [ObservableProperty] private List<DetailRow> _voteFacts = [];
    [ObservableProperty] private string _voteObstacle = string.Empty;
    [ObservableProperty] private bool _canVote;
    [ObservableProperty] private string _voteButtonText = string.Empty;

    // Investors
    [ObservableProperty] private List<InvestorRow> _investors = [];
    [ObservableProperty] private bool _hasNoInvestors;
    [ObservableProperty] private List<InvestorRow> _offers = [];
    [ObservableProperty] private bool _hasOffers;
    [ObservableProperty] private string _searchObstacle = string.Empty;
    [ObservableProperty] private bool _canSearch;
    public List<TermOption> ShareOptions { get; }

    // Stock exchange
    [ObservableProperty] private bool _isStock;
    [ObservableProperty] private List<DetailRow> _stockFacts = [];
    [ObservableProperty] private Points _curve = new();
    [ObservableProperty] private string _tradeObstacle = string.Empty;
    [ObservableProperty] private string _sellText = string.Empty;
    [ObservableProperty] private string _buyText = string.Empty;
    [ObservableProperty] private bool _canSell;
    [ObservableProperty] private bool _canBuy;
    [ObservableProperty] private decimal? _tradeShare = 5;
    public List<TermOption> PayoutOptions { get; }

    partial void OnTradeShareChanged(decimal? value) => ShowStock();

    public CompanyViewModel(Team team, GameWorld gameWorld, StadiumManager stadium, Func<ClubBoard> getBoard, Action onChanged)
    {
        _team = team;
        _gameWorld = gameWorld;
        _stadium = stadium;
        _getBoard = getBoard;
        _onChanged = onChanged;
        ShareOptions = Company.Rules.Shares.Select(s => new TermOption(s, $"{s} %")).ToList();
        if (ShareOptions.Count > 0) ShareOptions[0].IsSelected = true;
        PayoutOptions = Company.Rules.Payouts.Select(p => new TermOption(p, $"{p} %")).ToList();
    }

    public void OnActivated()
    {
        (Message, _asked) = (string.Empty, null);
        Refresh();
    }

    private static string Money(long amount) => FinanceViewModel.FormatFull(amount);

    public static string GetFormName(LegalForm form) => form switch
    {
        LegalForm.Limited => Tr.T("Limited company"),
        LegalForm.Stock   => Tr.T("Public company"),
        _                 => Tr.T("Members' club")
    };

    private static string GetFormText(LegalForm form) => form switch
    {
        LegalForm.Limited => Tr.T("The team belongs to a company. Investors can buy a part of it, the club keeps the majority."),
        LegalForm.Stock   => Tr.T("Everybody can buy shares. The price follows the squad, the table and the trust of the board."),
        _                 => Tr.T("The club belongs to its members. Nobody can buy a part of it.")
    };

    private void Refresh()
    {
        var board = _getBoard();
        RulesError = Company.Rules.Error;
        FormName = GetFormName(Data.Form);
        FormText = GetFormText(Data.Form);
        Facts =
        [
            new(Tr.T("Value of the club"), Money(Company.GetValue())),
            new(Tr.T("Belongs to the club"), $"{100 - Company.GetSoldShare()} %"),
            new(Tr.T("Can still be sold"), Data.Form == LegalForm.Members ? "0 %" : $"{Company.GetFreeShare()} %"),
            new(Tr.T("Costs of the legal form per season"), Money(Company.GetYearlyCosts(Data.Form)))
        ];

        HasNextForm = Company.GetNextForm() != null;
        if (Company.GetNextForm() is { } next)
        {
            NextFormName = Tr.F($"Change to: {GetFormName(next)}");
            NextFormText = GetFormText(next);
            double votes = Company.GetExpectedVotes(board);
            VoteFacts =
            [
                new(Tr.T("One-time costs"), Money(Company.GetConversionCosts())),
                new(Tr.T("Then per season"), Money(Company.GetYearlyCosts(next))),
                new(Tr.T("Mood of the members"), votes >= 58 ? Tr.T("They will probably agree") : votes > 42 ? Tr.T("Could go either way") : Tr.T("They will probably refuse"))
            ];
        }
        VoteObstacle = Company.GetVoteObstacle(board, Today);
        CanVote = VoteObstacle == "";
        VoteButtonText = Equals(_asked, VoteQuestion) ? Tr.T("Really? There is no way back") : Tr.T("Let the members vote");

        Investors = Data.Investors.Select(i =>
        {
            var type = Company.GetType(i);
            (string mood, string color) = i.Mood switch
            {
                >= 75 => (Tr.T("delighted"), Good),
                >= 50 => (Tr.T("satisfied"), Good),
                >= 30 => (Tr.T("impatient"), Grey),
                _     => (Tr.T("angry"), Bad)
            };
            return new InvestorRow(i, $"{type.Name}, {i.Share} %", type.Description, Tr.F($"Since {i.Date:dd.MM.yyyy}, dividend {Money((long)(i.Amount * i.Dividend / 100))} per season"),
                GetDemand(i, board), mood, color, _asked == i ? Tr.F($"Really? {Money(Company.GetBuyBackPrice(i))}") : Tr.T("Buy back"));
        }).ToList();
        HasNoInvestors = Investors.Count == 0;
        Offers = Data.Offers.Select(o => new InvestorRow(o, $"{Company.GetType(o).Name}: {Money(o.Amount)}", Company.GetType(o).Description,
            Tr.F($"For {o.Share} %, dividend {Money((long)(o.Amount * o.Dividend / 100))} per season"), GetDemand(o, board),
            Company.GetType(o).Fans switch { <= -5 => Tr.T("Fans: furious"), < 0 => Tr.T("Fans: sceptical"), _ => Tr.T("Fans: fine with it") },
            Company.GetType(o).Fans switch { <= -5 => Bad, < 0 => Grey, _ => Good }, _asked == o ? Tr.T("Really accept?") : Tr.T("Accept"))).ToList();
        HasOffers = Offers.Count > 0;
        SearchObstacle = Company.GetSearchObstacle(Today);
        CanSearch = SearchObstacle == "";

        ShowStock();
    }

    private static string GetDemand(Investor investor, ClubBoard board) => Tr.F($"Expects place {CompanyManager.GetGoal(investor, board)} or better");

    private void ShowStock()
    {
        IsStock = Data.Form == LegalForm.Stock;
        TradeObstacle = Company.GetTradeObstacle(Today);
        if (!IsStock) return;
        int share = (int)(TradeShare ?? 0);
        StockFacts =
        [
            new(Tr.T("Price of a share"), Tr.F($"{Company.GetPrice():0.00} €")),
            new(Tr.T("On the market"), $"{Data.FreeFloat} %")
        ];
        CanSell = TradeObstacle == "" && share > 0 && share <= Company.GetFreeShare();
        CanBuy = TradeObstacle == "" && share > 0 && share <= Data.FreeFloat;
        SellText = Tr.F($"Sell for {Money(Company.GetStockAmount(share, true))}");
        BuyText = Tr.F($"Buy back for {Money(Company.GetStockAmount(share, false))}");
        foreach (var option in PayoutOptions) option.IsSelected = option.Length == Data.Payout;
        var prices = Data.Prices;
        double low = prices.DefaultIfEmpty(0).Min(), range = Math.Max(0.5, prices.DefaultIfEmpty(0).Max() - low);
        Curve = new Points(prices.Count < 2 ? [new Point(0, CurveHeight / 2), new Point(CurveWidth, CurveHeight / 2)]
            : prices.Select((p, i) => new Point(CurveWidth * i / (prices.Count - 1), CurveHeight * (0.95 - 0.9 * (p - low) / range))));
    }

    private void Finish((bool Success, string Text) result)
    {
        _asked = null;
        (Message, MessageColor) = (result.Text, result.Success ? Good : Bad);
        if (result.Success) _onChanged();
        Refresh();
    }

    private const string VoteQuestion = "Vote";

    private bool Ask(object subject)
    {
        if (Equals(_asked, subject)) return true;
        _asked = subject;
        Message = string.Empty;
        Refresh();
        return false;
    }

    [RelayCommand]
    private void Vote()
    {
        if (Ask(VoteQuestion)) Finish(Company.CallVote(_getBoard(), Today));
    }

    [RelayCommand]
    private void SelectShare(TermOption? option)
    {
        foreach (var share in ShareOptions) share.IsSelected = share == option;
    }

    [RelayCommand]
    private void Search()
    {
        if (ShareOptions.FirstOrDefault(s => s.IsSelected) is { } share) Finish(Company.Search(share.Length, Today, Random.Shared));
    }

    [RelayCommand]
    private void AskForMore(InvestorRow? row)
    {
        if (row != null) Finish(Company.AskForMore(row.Investor, Random.Shared));
    }

    [RelayCommand]
    private void Accept(InvestorRow? row)
    {
        if (row != null && Ask(row.Investor)) Finish(Company.Accept(row.Investor, Today));
    }

    [RelayCommand]
    private void BuyBack(InvestorRow? row)
    {
        if (row != null && Ask(row.Investor)) Finish(Company.BuyBack(row.Investor));
    }

    [RelayCommand]
    private void SellShares() => Finish(Company.SellShares((int)(TradeShare ?? 0), Today));

    [RelayCommand]
    private void BuyShares() => Finish(Company.BuyShares((int)(TradeShare ?? 0), Today));

    [RelayCommand]
    private void SelectPayout(TermOption? option)
    {
        if (option == null) return;
        Data.Payout = option.Length;
        Refresh();
    }
}
