using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.Core.Services;

/// <summary>
/// Tactics of the computer teams: every coach has his own style, looks at the opponent before the match
/// and reacts to the score during it.
/// </summary>
public class ComputerTactics
{
    private enum CoachStyle { Balanced, Attacking, Defensive, Physical, Technical }

    // Strength that the home advantage is worth
    private const double HomeAdvantage = 0.4;
    // A defender who is so much weaker than the rest of his back four is attacked
    private const double WeakSpot = 1.0;
    // No new idea before so many minutes are over
    private const int MinutesBetweenChanges = 10;
    private const int LateMinute = 75;

    private readonly ManagerInterventionHandler _interventions;
    private int _lastChange;
    private string _lastIdea = "";

    public ComputerTactics(ManagerInterventionHandler interventions) => _interventions = interventions;

    /// <summary>Always the same for one club, so a team can be recognised.</summary>
    private static CoachStyle GetStyle(Team team) => (CoachStyle)(team.Id * 7 % 5);

    // -----------------------------------------------------------------------
    // Before the match
    // -----------------------------------------------------------------------

    public static TacticSettings Choose(Team team, Team opponent, bool isHome, bool isNeutral = false)
    {
        var style = GetStyle(team);
        double difference = PlayerMarket.GetStrength(team) - PlayerMarket.GetStrength(opponent)
                            + (isNeutral ? 0 : isHome ? HomeAdvantage : -HomeAdvantage);

        double courage = difference + (style == CoachStyle.Attacking ? 0.8 : style == CoachStyle.Defensive ? -0.8 : 0);
        var tactics = new TacticSettings
        {
            PlayStyle = courage switch
            {
                > 1.3  => PlayStyle.Offensive,
                > 0.4  => PlayStyle.ControlledAttack,
                > -1.0 => PlayStyle.Normal,
                > -2.2 => PlayStyle.Cautious,
                _      => PlayStyle.CounterAttack
            },
            // The weaker team fights
            Hardness = style == CoachStyle.Technical ? Hardness.Fair
                : style == CoachStyle.Physical || difference < -1.2 ? Hardness.Rough : Hardness.Normal,
            Pressing = style is CoachStyle.Attacking or CoachStyle.Physical && difference > -0.5,
            OffsideTrap = style == CoachStyle.Balanced && difference > 0,
            PositionalDiscipline = style == CoachStyle.Defensive ? 5 : style == CoachStyle.Attacking ? 2 : 3
        };

        var strikers = team.Players.Where(p => p.Position == Position.ST).ToList();
        if (style == CoachStyle.Technical) (tactics.SpecialTactic, tactics.PassingLength) = (SpecialTactic.SlowBuildUp, 1);
        else if (tactics.PlayStyle == PlayStyle.CounterAttack || strikers.Count(p => p.HasSkill(SkillType.Speed)) >= 2) tactics.PassingLength = 5;
        if (style == CoachStyle.Physical && strikers.Any(p => p.HasSkill(SkillType.Heading))) tactics.SpecialTactic = SpecialTactic.HighCrosses;

        tactics.AttackSide = FindWeakSide(opponent);
        return tactics;
    }

    /// <summary>Attacks run against the other side: our left wing meets their right back.</summary>
    private static AttackSide FindWeakSide(Team opponent)
    {
        double Best(Position position) =>
            opponent.Players.Where(p => p.Position == position).Select(p => p.MainSkill).DefaultIfEmpty(0).Max();
        double left = Best(Position.LB), right = Best(Position.RB), middle = Best(Position.CB);
        double average = (left + right + middle) / 3;
        var (side, value) = left <= right ? (AttackSide.Right, left) : (AttackSide.Left, right);
        if (middle < value) (side, value) = (AttackSide.Middle, middle);
        return average - value >= WeakSpot ? side : AttackSide.None;
    }

    // -----------------------------------------------------------------------
    // During the match
    // -----------------------------------------------------------------------

    /// <summary>Called once per minute. Returns true if the tactics were changed.</summary>
    public bool Tick(LiveMatchState state, bool isHome)
    {
        int minute = state.CurrentMinute;
        if (minute < 45 || minute >= state.EndMinute - 1 || _lastChange > 0 && minute - _lastChange < MinutesBetweenChanges) return false;

        var squad = isHome ? state.Home : state.Away;
        int lead = (state.HomeGoals - state.AwayGoals) * (isHome ? 1 : -1);
        int missing = squad.PitchPlayers.Count(p => p.RedCard);
        int late = LateMinute + state.EndMinute - 90;

        var tactics = squad.Tactics.Clone();
        string idea;
        if (lead <= -3)
        {
            // Lost, no injuries and cards for nothing
            (idea, tactics.Commitment, tactics.Hardness) = ("given up", Commitment.Low, Hardness.Fair);
            tactics.PlayStyle = PlayStyle.Cautious;
        }
        else if (lead < 0 && minute >= late)
        {
            (idea, tactics.PlayStyle, tactics.Commitment) = ("all out", PlayStyle.AllOutAttack, Commitment.Percent150);
            (tactics.SpecialTactic, tactics.TimeWasting) = (SpecialTactic.LongBallsToStrikers, TimeWasting.Never);
        }
        else if (lead < 0 && minute >= 60 || lead == -2)
        {
            (idea, tactics.PlayStyle, tactics.Commitment) = ("forward", PlayStyle.Offensive, Commitment.Percent120);
            tactics.TimeWasting = TimeWasting.Never;
        }
        else if (lead >= 3)
        {
            (idea, tactics.PlayStyle, tactics.Commitment) = ("save strength", PlayStyle.Normal, Commitment.Low);
            (tactics.SpecialTactic, tactics.Pressing) = (SpecialTactic.CalmDown, false);
        }
        else if (lead > 0 && minute >= late)
        {
            (idea, tactics.PlayStyle) = ("hold", lead == 1 ? PlayStyle.CounterAttack : PlayStyle.Cautious);
            (tactics.SpecialTactic, tactics.TimeWasting) = (SpecialTactic.CalmDown, TimeWasting.FinalStages);
            tactics.Commitment = Commitment.Normal100;
        }
        else if (missing > 0 && lead >= 0)
        {
            (idea, tactics.PlayStyle, tactics.PositionalDiscipline) = ("short-handed", PlayStyle.CounterAttack, 5);
        }
        else return false;

        if (idea == _lastIdea) return false;
        (_lastIdea, _lastChange) = (idea, minute);
        _interventions.ChangeTactics(state, isHome, tactics,
            Tr.F($"{squad.Team.Name} changes the tactics: {Tr.Name(tactics.PlayStyle)}, commitment {Tr.Name(tactics.Commitment)}."));
        return true;
    }
}
