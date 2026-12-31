using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

public enum SubstitutionAnswer
{
    Rest,
    Practice,
    Tactics,
    Applause,
    YellowCard,
    Decision
}

/// <summary>
/// A player who was good and still had to leave the pitch asks why. It does not happen often, and an honest answer
/// that fits is worth a little. On average nothing is won, so nobody has to substitute because of it.
/// </summary>
public class SubstitutionTalk
{
    public const double GoodNote = 7.0;
    private const double Chance = 0.35;
    // Who leaves shortly before the end has no reason to ask
    private const int LatestMinute = 82;
    private const int DaysBetweenQuestions = 45;
    private const int MemoryDays = 90;
    private const int ApplauseMinute = 65;
    private const int YoungAge = 21;
    private const double Tired = 0.6;
    private const double WeakCondition = 50;

    private readonly SquadMatchState _squad;
    private readonly PlayerMatchSlot _slot;
    private readonly int _lead;
    private readonly bool _isHome;
    private readonly TransferState _state;
    private readonly DateTime _today;

    public Player Player => _slot.Player;
    public int Minute => _slot.SubstitutedAtMinute ?? 0;
    public double Note { get; }

    private SubstitutionTalk(LiveMatchState match, SquadMatchState squad, PlayerMatchSlot slot, TransferState state, DateTime today)
    {
        (_squad, _slot, _state, _today) = (squad, slot, state, today);
        _isHome = ReferenceEquals(squad, match.Home);
        _lead = _isHome ? match.HomeGoals - match.AwayGoals : match.AwayGoals - match.HomeGoals;
        Note = MatchNoteCalculator.Calculate(match, squad, slot);
    }

    /// <summary>The player who wants to know it after this match, usually nobody.</summary>
    public static SubstitutionTalk? Find(LiveMatchState match, int teamId, TransferState state, DateTime today, Random random)
    {
        var squad = match.Home.Team.Id == teamId ? match.Home : match.Away;
        var talk = squad.PitchPlayers.Concat(squad.BenchPlayers).Distinct()
            .Where(s => s is { WasSubstituted: true, IsInjured: false, CameOn: false, SubstitutedAtMinute: <= LatestMinute })
            .Where(s => !state.PlayerCare.Any(c => c.Kind == PlayerCareKind.Substitution && c.PlayerId == s.Player.Id && (today - c.Date).TotalDays < DaysBetweenQuestions))
            .Select(s => new SubstitutionTalk(match, squad, s, state, today))
            .Where(t => t.Note >= GoodNote).MaxBy(t => t.Note);
        return talk != null && random.NextDouble() < Chance * GetPride(talk.Player) ? talk : null;
    }

    private static bool Is(Player player, PlayerCharacter character) => player.Character1 == character || player.Character2 == character;
    private static bool Is(Player player, PlayerProperty property) => player.Property1 == property || player.Property2 == property;
    private static bool IsStar(Player player) => Is(player, PlayerCharacter.StarAttitude) || Is(player, PlayerCharacter.TeenStar) || Is(player, PlayerProperty.Egoist);
    private static bool IsCalm(Player player) => Is(player, PlayerCharacter.ModelProfessional) || Is(player, PlayerCharacter.Phlegmatic);

    private static double GetPride(Player player) =>
        IsStar(player) || Is(player, PlayerCharacter.Sulky) || Is(player, PlayerCharacter.Hothead) ? 2 : IsCalm(player) ? 0.4 : 1;

    /// <summary>1 = he is happy with it, -1 = he feels fooled. Everything can be checked in the match.</summary>
    public double GetFit(SubstitutionAnswer answer)
    {
        bool isTeamPlayer = Is(Player, PlayerCharacter.Leader) || Is(Player, PlayerCharacter.Figurehead) || Is(Player, PlayerCharacter.ClubFan);
        double fit = answer switch
        {
            SubstitutionAnswer.Rest       => _slot.Fatigue >= Tired || Player.Condition < WeakCondition ? 0.6 : -0.5,
            SubstitutionAnswer.Practice   => (_lead >= 2 || HasYoungSubstitute ? 0.4 : -0.3) + (isTeamPlayer ? 0.3 : 0) - (IsStar(Player) ? 0.5 : 0),
            // Never wrong, never really good
            SubstitutionAnswer.Tactics    => IsCalm(Player) ? 0.3 : 0,
            SubstitutionAnswer.Applause   => _isHome && _lead > 0 && Minute >= ApplauseMinute ? IsStar(Player) ? 0.9 : 0.6 : -0.4,
            SubstitutionAnswer.YellowCard => _slot.YellowCards > 0 ? 0.5 : -0.8,
            _                             => IsCalm(Player) ? -0.1 : -0.6
        };
        return Math.Clamp(fit, -1, 1);
    }

    private bool HasYoungSubstitute => _squad.PitchPlayers.Any(s => s.CameOn && s.Player.GetAge(_today) <= YoungAge);

    public string Question => IsStar(Player) || Is(Player, PlayerCharacter.Hothead)
        ? Tr.F($"\"I was one of the best and you take me off after {Minute} minutes! Why?\"")
        : Tr.F($"\"Boss, I had a good match. Why did I have to leave after {Minute} minutes?\"");

    public static string GetText(SubstitutionAnswer answer) => answer switch
    {
        SubstitutionAnswer.Rest       => Tr.T("\"Your legs were tired. I still need you.\""),
        SubstitutionAnswer.Practice   => Tr.T("\"The others need match practice, too.\""),
        SubstitutionAnswer.Tactics    => Tr.T("\"That was tactics, nothing against you.\""),
        SubstitutionAnswer.Applause   => Tr.T("\"You had earned the applause of the fans.\""),
        SubstitutionAnswer.YellowCard => Tr.T("\"You had a yellow card, I did not want to risk it.\""),
        _                             => Tr.T("\"I decide who plays.\"")
    };

    public CareResult Answer(SubstitutionAnswer answer)
    {
        double fit = GetFit(answer);
        double before = Player.Motivation;
        Player.Motivation = Math.Clamp(before + fit * (fit > 0 ? 4 : 6), 0, 100);
        _state.PlayerCare.RemoveAll(c => (_today - c.Date).TotalDays > MemoryDays);
        _state.PlayerCare.Add(new PastCare(_today.Date, Player.Id, PlayerCareKind.Substitution));
        string text = fit switch
        {
            > 0.45 => Tr.F($"{Player.ShortName} smiles. \"All right, boss. Thank you.\""),
            > 0.1  => Tr.F($"{Player.ShortName} nods. \"I can understand that.\""),
            > -0.2 => Tr.F($"{Player.ShortName} shrugs his shoulders and goes to the showers."),
            _      => Tr.F($"{Player.ShortName} shakes his head. \"That is not true, and you know it.\"")
        };
        if (answer == SubstitutionAnswer.Decision && fit <= -0.2) text = Tr.F($"{Player.ShortName} says nothing more and leaves.");
        return new CareResult(text, Tr.F($"Motivation of {Player.ShortName} {Player.Motivation - before:+0.#;-0.#;0}"));
    }
}
