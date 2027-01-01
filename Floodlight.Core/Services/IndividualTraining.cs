using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.Core.Services;

/// <summary>Rules of the individual training. TrainingViewModel applies them to every unit.</summary>
public static class IndividualTraining
{
    public const int FullMinutes = 70;
    public const int ShortMinutes = 30;
    // The rules for the minutes count for a week after the match
    private const int RuleDays = 7;
    // An injured player can start to build up again in the last days
    public const int RebuildDays = 14;
    // From here on everybody else learns the same skill more slowly
    private const int FocusGroup = 3;

    private const double RebuildCondition = 1.2;
    private const double RebuildFreshness = 1.0;
    private const double ShiftCondition = 2.0;
    private const double ShiftFreshness = 4.0;
    private const double ShiftMotivation = 1.5;

    /// <summary>Minutes in the last match, null if there was none in the last week.</summary>
    public static int? GetMinutes(IndividualPlan plan, Player player, DateTime today) =>
        plan.LastMatch is { } date && (today.Date - date.Date).TotalDays is >= 0 and <= RuleDays
            ? plan.LastMinutes.GetValueOrDefault(player.Id) : null;

    /// <summary>What really happens today and why it is not the setting of the player. The reason is empty if it is.</summary>
    public static (TrainingIntensity Intensity, string Reason) GetIntensity(IndividualPlan plan, Player player, DateTime today)
    {
        var own = plan.Get(player).Intensity;
        if (own == TrainingIntensity.Rebuild || player.InjuryDaysRemaining > 0) return (own, "");

        // Body before rules
        if (player.Condition < 30)
            return player.Freshness < 70 ? (TrainingIntensity.Rebuild, Tr.T("no condition and tired")) : (TrainingIntensity.Hard, Tr.T("no condition"));

        var result = (Intensity: own, Reason: "");
        if (GetMinutes(plan, player, today) is { } minutes)
        {
            var rule = minutes > FullMinutes ? plan.AfterFullMatch : minutes >= ShortMinutes ? plan.AfterHalfMatch
                : minutes > 0 ? plan.AfterShortMatch : plan.WithoutMatch;
            if (rule is { } intensity && intensity != own) result = (intensity, Tr.F($"{minutes} minutes in the last match"));
        }

        if (player.Freshness < 30 && result.Intensity != TrainingIntensity.Easy) return (TrainingIntensity.Easy, Tr.T("very tired"));
        if (player.Freshness < 50 && result.Intensity == TrainingIntensity.Hard) return (TrainingIntensity.Medium, Tr.T("tired"));
        if (player.Condition < 50 && player.Freshness >= 70 && result.Intensity == TrainingIntensity.Easy) return (TrainingIntensity.Medium, Tr.T("little condition"));
        return result;
    }

    /// <summary>Factor for condition, tiredness and risk of an injury.</summary>
    public static double GetLoad(TrainingIntensity intensity) => intensity switch
    {
        TrainingIntensity.Easy => 0.6,
        TrainingIntensity.Hard => 1.4,
        _                      => 1.0
    };

    public static double GetLearning(TrainingIntensity intensity) => intensity switch
    {
        TrainingIntensity.Easy => 0.8,
        TrainingIntensity.Hard => 1.2,
        _                      => 1.0
    };

    /// <summary>Unit on his own. Injured players do half of it, and only shortly before they are back.</summary>
    public static void Rebuild(Player player)
    {
        bool isInjured = player.InjuryDaysRemaining > 0;
        if (isInjured && player.InjuryDaysRemaining > RebuildDays) return;
        player.Condition = Limit(player.Condition + RebuildCondition * GetConditionShare(player) * (isInjured ? 0.5 : 1));
        if (!isInjured) player.Freshness = Limit(player.Freshness - RebuildFreshness);
    }

    public static void OrderExtraShift(Player player, PlayerTraining training, bool isOrdered)
    {
        training.HasExtraShift = isOrdered;
        training.IsShiftFair = isOrdered && (player.Condition < 50 || player.Motivation < 50);
    }

    /// <summary>One more unit per training day. Who does not need it takes it as a punishment.</summary>
    public static void WorkExtraShift(Player player, bool isFair)
    {
        player.Condition = Limit(player.Condition + ShiftCondition * GetConditionShare(player));
        player.Freshness = Limit(player.Freshness - ShiftFreshness);
        player.Motivation = Limit(player.Motivation + (isFair ? 0 : -ShiftMotivation * (HumorService.IsTouchy(player) ? 2 : 1)));
    }

    /// <summary>The fitter a player is, the less another unit brings.</summary>
    public static double GetConditionShare(Player player) => Math.Min(1.0, (100 - player.Condition) / 50.0);

    // --- Skills ---

    /// <summary>Weaknesses first, then everything that fits the position. Passes are for everybody, set pieces for everybody in the field.</summary>
    public static List<SkillType> GetFocusSkills(Player player)
    {
        var weak = player.Skills.Where(s => s.Level < 0).Select(s => s.Type);
        IEnumerable<SkillType> set = player.Position == Position.GK
            ? [SkillType.OneOnOne, SkillType.Passing, SkillType.LongKicks, SkillType.LongThrows]
            : [SkillType.Passing, SkillType.Penalties, SkillType.FreeKicks];
        return weak.Concat(SkillCatalog.GetSkills(player.Position)).Concat(set).Distinct().Where(s => !player.HasSkill(s)).ToList();
    }

    public static bool IsFull(Player player) => player.Skills.Count(s => s.Level > 0) >= SkillCatalog.MaxStrengths;

    /// <summary>The strength that goes when a player learns one more than he can keep, null if there is still room.</summary>
    public static PlayerSkill? GetForgotten(IndividualPlan plan, Player player, SkillType? learned = null)
    {
        var strengths = player.Skills.Where(s => s.Level > 0 && s.Type != learned).ToList();
        if (strengths.Count < SkillCatalog.MaxStrengths) return null;
        if (strengths.FirstOrDefault(s => s.Type == plan.Get(player).Forget) is { } chosen) return chosen;
        // The first skills of a position are the most important ones
        var order = SkillCatalog.GetSkills(player.Position).ToList();
        return strengths.MaxBy(s => order.IndexOf(s.Type) is var index and >= 0 ? index : order.Count);
    }

    /// <summary>Gain of the focus in a unit. A little is possible in every unit, much more if the whole team trains it.</summary>
    public static double GetFocusGain(IndividualPlan plan, Team team, SkillType focus, double unitGain)
    {
        int count = team.Players.Count(p => plan.Players.TryGetValue(p.Id, out var t) && t.Focus == focus);
        return unitGain + (unitGain + 0.03) * Math.Min(1.0, (double)FocusGroup / Math.Max(1, count));
    }

    // --- Positions ---

    // Percent in one unit for a player between 22 and 29 and a position close to his own
    private const double PositionGain = 0.6;
    // The unit made for it
    private const double PositionUnit = 3;
    // A whole match on this position
    private const double PositionMatch = 3;

    /// <summary>All positions he does not know yet, the easiest first. Goalkeepers stay in the goal.</summary>
    public static List<Position> GetNewPositions(Player player) => player.Position == Position.GK ? []
        : SidePositions.Field.Where(p => p != player.Position && PositionCompatibilityManager.GetMultiplier(player.Position, p) < SidePositions.KnownFit
            && !SidePositions.Has(player.Position, player.SidePosition, p) && player.PositionProgress.GetValueOrDefault(p) < 100)
            .OrderByDescending(p => PositionCompatibilityManager.GetMultiplier(player.Position, p)).ToList();

    /// <summary>1 = nearly the same job, a striker needs much longer to become a full-back.</summary>
    public static double GetPositionEase(Player player, Position target) => PositionCompatibilityManager.GetMultiplier(player.Position, target) switch
    {
        >= 0.85 => 1.0,
        >= 0.75 => 0.75,
        >= 0.5  => 0.5,
        _       => 0.3
    };

    /// <summary>Percent in this unit, without age and intensity. Every position he has already learned makes the next one harder.</summary>
    public static double GetPositionGain(IndividualPlan plan, Team team, Player player, Position target, string trainingType)
    {
        int count = team.Players.Count(p => plan.Players.TryGetValue(p.Id, out var t) && t.NewPosition != null);
        return PositionGain * GetPositionEase(player, target) * (trainingType == "SecondaryPositions" ? PositionUnit : 1)
               / (1 + player.PositionProgress.Values.Count(p => p >= 100)) * Math.Min(1.0, (double)FocusGroup / Math.Max(1, count));
    }

    /// <summary>True if he knows the position now.</summary>
    public static bool LearnPosition(Player player, PlayerTraining training, double percent)
    {
        if (training.NewPosition is not { } target) return false;
        double progress = Math.Min(100, player.PositionProgress.GetValueOrDefault(target) + percent);
        player.PositionProgress[target] = progress;
        if (progress < 100) return false;
        training.NewPosition = null;
        return true;
    }

    // --- Matches ---

    /// <summary>Call this after every match of the team. Returns who knows a new position now.</summary>
    public static List<(Player Player, Position Position)> RememberMinutes(IndividualPlan plan, SquadMatchState squad, DateTime date)
    {
        plan.LastMatch = date.Date;
        plan.LastMinutes = squad.PitchPlayers.Where(p => p.MinutesPlayed > 0)
            .GroupBy(p => p.Player.Id).ToDictionary(g => g.Key, g => g.Max(p => p.MinutesPlayed));
        foreach (int id in plan.LastMinutes.Keys)
            if (plan.Players.TryGetValue(id, out var training)) training.PlaysWithYouth = false;
        // Everybody slowly learns the position he plays on, with the focus on it in training a bit faster
        var learned = new List<(Player, Position)>();
        foreach (var slot in squad.PitchPlayers.Where(p => p.MinutesPlayed > 0))
        {
            PositionChange.AddMatch(slot.Player, slot.AssignedPosition, slot.MinutesPlayed);
            var (player, position) = (slot.Player, slot.AssignedPosition);
            if (!GetNewPositions(player).Contains(position)) continue;

            var training = plan.Players.GetValueOrDefault(player.Id);
            bool isFocus = training?.NewPosition == position;
            double percent = 100.0 / PositionChange.GetNeeded(player, date);
            if (isFocus) percent = Math.Max(percent, PositionMatch * GetPositionEase(player, position));
            double progress = player.PositionProgress.GetValueOrDefault(position) + percent * Math.Min(1, slot.MinutesPlayed / 90.0);
            // 30 times a thirtieth is a bit less than everything
            player.PositionProgress[position] = progress > 99.99 ? 100 : progress;
            if (progress <= 99.99) continue;
            if (isFocus) training!.NewPosition = null;
            learned.Add((player, position));
        }
        return learned;
    }

    /// <summary>Sunday: match of the youth, then the extra shifts are over. Returns who has played.</summary>
    public static List<Player> FinishWeek(IndividualPlan plan, Team team, DateTime sunday)
    {
        var regulars = team.Players.OrderByDescending(p => p.MainSkill).Take(14).ToHashSet();
        var played = new List<Player>();
        foreach (var player in team.Players)
        {
            if (!plan.Players.TryGetValue(player.Id, out var training)) continue;
            training.HasExtraShift = false;
            if (!training.PlaysWithYouth || player.InjuryDaysRemaining > 0 || GetMinutes(plan, player, sunday) > 0) continue;

            played.Add(player);
            player.Condition = Limit(player.Condition + 4 * GetConditionShare(player));
            player.Freshness = Limit(player.Freshness - 14);
            player.Form = Math.Round(Math.Min(PlayerFitness.MaxForm, player.Form + 0.6), 2);
            // The young are happy about every match, a regular player is not
            player.Motivation = Limit(player.Motivation + (player.GetAge(sunday) <= 21 ? 3 : regulars.Contains(player) ? -6 : -1));
        }
        foreach (int id in plan.Players.Keys.Where(id => team.Players.All(p => p.Id != id)).ToList()) plan.Players.Remove(id);
        return played;
    }

    private static double Limit(double value) => Math.Round(Math.Clamp(value, 0, 100), 2);
}
