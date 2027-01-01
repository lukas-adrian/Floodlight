using Floodlight.Core.Resources;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

public enum NegotiationStage
{
    // Transfer fee or loan with the club of the player
    Club,
    // Contract with the player
    Player,
    Success,
    Failed
}

/// <summary>
/// One meeting: first with the club, then with the player. Both sides have a limit they do not tell, and with every
/// offer that is too low their patience gets smaller.
/// </summary>
public class Negotiation
{
    public const int StartPatience = 5;
    // Offers under this share of the limit are an insult
    private const double InsultShare = 0.65;
    // Under this share they do not even take it seriously
    private const double LaughShare = 0.4;
    // Nearly agreed
    private const double CloseShare = 0.93;
    private const double RivalBuysChance = 0.12;
    // Nobody who was laughing about the club wants to hear from it again soon
    private const int DaysAfterRefusal = 60;
    // How much of the way to their limit they go per round
    private const double Concession = 0.35;
    // A buy option makes a loan cheaper, because the owner can expect money
    // What the best manager gets cheaper
    private const double NegotiationShare = 0.05;
    private const double LanguageShare = 0.05;
    private const double PopularityShare = 0.04;
    private const double OptionDiscount = 0.7;
    // Usual fee for a loan of one season, as share of the value
    private const double LoanFeeShare = 0.1;

    private readonly TransferMarket _market;
    private readonly GameWorld _gameWorld;
    private readonly Random _random;
    private readonly DateTime _today;
    // 0 = nothing upsets them, 1 = every wrong number counts double
    private readonly double _clubTemper;
    private readonly double _playerTemper;
    private int _lostPatience;
    private readonly double _clubLimit;
    private readonly double _playerLimit;
    private double _playerValue;
    private long _agreedFee;
    // The last offer was so low that it is only funny
    private bool _isLaughing;

    public Appointment Appointment { get; }
    public Player Player { get; }
    /// <summary>The managed team.</summary>
    public Team Team { get; }
    /// <summary>Club of the player, the own one when a contract is extended.</summary>
    public Team Club { get; }
    public Team? Rival { get; }

    public NegotiationStage Stage { get; private set; }
    /// <summary>What the player says if he would never come. Empty text = he is interested.</summary>
    public string Refusal { get; } = "";
    public int Patience { get; private set; } = StartPatience;
    /// <summary>0 = nothing upsets the other side, 1 = one wrong offer can cost a lot of patience.</summary>
    public double Temper => Stage == NegotiationStage.Club ? _clubTemper : _playerTemper;
    /// <summary>0 = relaxed, 1 = furious. Meant as strength of a morph between two faces.</summary>
    public double Anger => Stage == NegotiationStage.Success ? 0 : 1 - Patience / (double)StartPatience;
    /// <summary>Face of the club or the player, comes from the patience and the last offer.</summary>
    public NegotiationMood Mood => Stage switch
    {
        NegotiationStage.Success => NegotiationMood.Happy,
        _ when Refusal != ""     => NegotiationMood.Laughing,
        NegotiationStage.Failed  => NegotiationMood.Angry,
        _ when _isLaughing       => NegotiationMood.Laughing,
        _ => Patience switch
        {
            >= StartPatience => NegotiationMood.Friendly,
            >= 3             => NegotiationMood.Neutral,
            2                => NegotiationMood.Annoyed,
            _                => NegotiationMood.Angry
        }
    };
    /// <summary>Transfer or loan fee the club asks for.</summary>
    public long ClubDemand { get; private set; }
    public ContractOffer PlayerDemand { get; private set; } = new();
    /// <summary>Usual fee for keeping a player after a loan.</summary>
    public long UsualOption { get; }

    /// <summary>Fee the club has agreed to, paid as soon as the player signs.</summary>
    public long AgreedFee => _agreedFee;

    public bool IsLoan => Appointment.Kind == AppointmentKind.Loan;

    public Negotiation(TransferMarket market, GameWorld gameWorld, Team team, Appointment appointment, Random random)
    {
        _market = market;
        _gameWorld = gameWorld;
        _random = random;
        _today = gameWorld.CurrentDate;
        Appointment = appointment;
        Team = team;
        Player = gameWorld.Players[appointment.PlayerId];
        Club = gameWorld.Teams[Player.TeamId!.Value];
        Rival = appointment.RivalTeamId is { } id ? gameWorld.Teams.GetValueOrDefault(id) : null;

        // Always the same for this club, so the manager gets to know it
        _clubTemper = new Random(Club.Id * 7919).NextDouble();
        _playerTemper = GetTemper(Player);

        // Another club makes both more expensive
        double pressure = Rival != null ? 1.08 : 1.0;
        double value = PlayerMarket.GetValue(Player, _today);
        double price = IsLoan ? value * LoanFeeShare : market.GetAskingPrice(Player, Club, _today);
        price *= market.GetPartnerPrice(Club, team, IsLoan);
        var skills = gameWorld.TransferState.Career.Skills;
        double talent = 1 - NegotiationShare * skills.GetEffect(ManagerSkill.Negotiation);
        _clubLimit = price * talent * pressure * (0.88 + random.NextDouble() * 0.12);
        ClubDemand = PlayerMarket.Round(_clubLimit * (1.15 + random.NextDouble() * 0.2));
        UsualOption = PlayerMarket.Round(value * 1.15);

        double wage = TransferMarket.GetWageDemand(Player, team);
        // He is glad if somebody speaks his language
        if (Player.NationalityId != team.NationalityId) wage *= 1 - LanguageShare * skills.GetEffect(ManagerSkill.Languages);
        // The word gets around among the players
        wage *= 1 - PopularityShare * ManagerImage.GetEffect(gameWorld.TransferState.Career.Image.Players);
        _playerLimit = wage * talent * pressure * (0.92 + random.NextDouble() * 0.1);
        _playerValue = _playerLimit * (1.18 + random.NextDouble() * 0.2);
        PlayerDemand = ContractValue.Create(_playerValue, Player, team, _today);

        Stage = appointment.Kind is AppointmentKind.Buy or AppointmentKind.Loan ? NegotiationStage.Club : NegotiationStage.Player;

        if (appointment.Kind == AppointmentKind.Extend || TransferMarket.IsInterested(Player, team)) return;
        Stage = NegotiationStage.Failed;
        Refusal = GetRefusal();
        market.Block(Player, _today, DaysAfterRefusal);
    }

    private static double GetTemper(Player player)
    {
        double temper = 0.25 + new Random(player.Id * 7919).NextDouble() * 0.4;
        foreach (var character in new[] { player.Character1, player.Character2 })
            temper += character switch
            {
                PlayerCharacter.Hothead or PlayerCharacter.Troublemaker => 0.4,
                PlayerCharacter.Sulky or PlayerCharacter.ScandalMonger or PlayerCharacter.TeenStar => 0.25,
                PlayerCharacter.Cheerful or PlayerCharacter.ModelProfessional or PlayerCharacter.NervesOfSteel or PlayerCharacter.ClubFan => -0.25,
                _ => 0
            };
        return Math.Clamp(temper, 0, 1);
    }

    private string GetRefusal()
    {
        string[] answers =
        [
            Tr.F($"{Team.Name}? I thought this was a charity match."),
            Tr.T("Good one! And now tell me who really wants to buy me."),
            Tr.F($"My dog would not even bury his bone at {Team.Name}."),
            Tr.T("I only came because the coffee is free. Is there cake too?"),
            Tr.T("Wait, I have to tell my agent. He has not laughed for weeks."),
            Tr.F($"I would have to look up {Team.Name} on a map first.")
        ];
        return $"{Player.ShortName}: {answers[_random.Next(answers.Length)]}";
    }

    /// <summary>Offers a fee for a transfer. Returns the answer.</summary>
    public string OfferFee(long fee)
    {
        if (fee > Team.TransferBudgetEur) return Tr.T("You do not have that much money.");
        if (fee < _clubLimit) return RefuseFee(fee / _clubLimit);

        _agreedFee = fee;
        Stage = NegotiationStage.Player;
        Patience = StartPatience;
        _isLaughing = false;
        return Tr.F($"{Club.Name} agrees. Now you have to convince the player.");
    }

    /// <summary>wageShare = percent of the wage the own club pays. option = null without a buy option.</summary>
    public string OfferLoan(long fee, int wageShare, long? option)
    {
        if (fee > Team.TransferBudgetEur) return Tr.T("You do not have that much money.");
        if (option < UsualOption * 0.85) return Tr.F($"{Club.Name}: For this buy option we do not give {Player.ShortName} away. Think of about {UsualOption:N0} euros.");

        // The part of the wage that stays with the owner has to be in the fee
        double limit = _clubLimit * (option != null ? OptionDiscount : 1.0) + Player.WageEur * (100 - wageShare) / 100.0;
        if (fee < limit) return RefuseFee(fee / limit);

        _market.Loan(Player, Club, Team, fee, wageShare, option, _today);
        Stage = NegotiationStage.Success;
        return Tr.F($"{Player.ShortName} plays for {Team.Name} until the end of the season.");
    }

    private string RefuseFee(double share)
    {
        if (LosePatience(share)) return Tr.F($"{Club.Name} breaks off the negotiation.");
        if (Rival != null && _random.NextDouble() < RivalBuysChance)
        {
            Stage = NegotiationStage.Failed;
            _market.SellToRival(Player, Club, Rival, _today);
            return Tr.F($"While you were negotiating, {Rival.Name} has signed {Player.ShortName}.");
        }
        ClubDemand = Math.Max(PlayerMarket.Round(_clubLimit), PlayerMarket.Round(ClubDemand - (ClubDemand - _clubLimit) * Concession));
        // Rounding must not lead to a demand that is refused
        while (ClubDemand < _clubLimit) ClubDemand = PlayerMarket.Round(ClubDemand * 1.03) + 1;
        return share < InsultShare ? Tr.F($"{Club.Name}: This is not a serious offer!")
            : _lostPatience > 1 ? Tr.F($"{Club.Name}: Please stop wasting our time. We expect a much better offer now.")
            : share > CloseShare ? Tr.F($"{Club.Name}: We are close, but it is not enough yet.")
            : Tr.F($"{Club.Name}: That is too little for us.");
    }

    /// <summary>Offers a contract to the player. Returns the answer.</summary>
    public string OfferContract(ContractOffer offer)
    {
        double value = ContractValue.Get(offer, Player, Team, _today);
        if (value < _playerLimit)
        {
            double share = value / _playerLimit;
            if (LosePatience(share))
            {
                if (Rival != null && Appointment.Kind is AppointmentKind.Extend or AppointmentKind.Free && _market.SignWithRival(Player, Rival, _today))
                    return Tr.F($"{Player.ShortName} breaks off and signs with {Rival!.Name} for the next season.");
                return Tr.F($"{Player.ShortName} breaks off the negotiation.");
            }
            _playerValue = Math.Max(_playerLimit, _playerValue - (_playerValue - _playerLimit) * Concession);
            PlayerDemand = ContractValue.Create(_playerValue, Player, Team, _today);
            return share < InsultShare ? Tr.F($"{Player.ShortName}: Do you want to make fun of me?")
                : _lostPatience > 1 ? Tr.F($"{Player.ShortName}: That really annoys me. Think about it well before you say the next number.")
                : Math.Abs(offer.Years - ContractValue.GetPreferredYears(Player, _today)) >= 2 ? Tr.F($"{Player.ShortName}: I do not like the length of the contract.")
                : share > CloseShare ? Tr.F($"{Player.ShortName}: There is not much missing.")
                : Tr.F($"{Player.ShortName}: I expect more than that.");
        }

        switch (Appointment.Kind)
        {
            case AppointmentKind.Buy:
                _market.CompleteTransfer(Player, Club, Team, _agreedFee, offer, _today);
                break;
            case AppointmentKind.Extend:
                _market.Extend(Player, Team, offer, _today);
                break;
            case AppointmentKind.Free:
                Player.Terms.NextTeamId = Team.Id;
                Player.Terms.NextContract = offer;
                break;
        }
        Stage = NegotiationStage.Success;
        return Appointment.Kind == AppointmentKind.Free
            ? Tr.F($"{Player.ShortName} signs and comes on July 1st.")
            : Tr.F($"{Player.ShortName} signs until 30.06.{Player.ContractValidUntil}.");
    }

    /// <summary>The own side leaves the meeting.</summary>
    public void BreakOff()
    {
        if (Stage is NegotiationStage.Success or NegotiationStage.Failed) return;
        Stage = NegotiationStage.Failed;
        // Nobody is angry, a new appointment is possible soon
        _market.Block(Player, _today, days: 7);
    }

    /// <summary>True if they have had enough.</summary>
    private bool LosePatience(double share)
    {
        // Close to the limit nobody gets angry, the further away the more it costs. A touchy one takes it worse
        _lostPatience = share < LaughShare ? 3 : share < InsultShare ? 2 : 1;
        double extra = share > CloseShare ? 0 : Temper * (0.25 + 0.9 * (1 - share));
        if (_lostPatience < 3 && _random.NextDouble() < extra) _lostPatience++;
        Patience -= _lostPatience;
        _isLaughing = share < LaughShare;
        if (Patience > 0) return false;
        Patience = 0;
        Stage = NegotiationStage.Failed;
        _market.Block(Player, _today, days: 28);
        return true;
    }
}
