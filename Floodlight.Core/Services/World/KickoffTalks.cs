using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>What the manager says in the dressing room before the match.</summary>
public enum KickoffTalkType
{
    Calm,
    Encourage,
    Pressure,
    Anger,
    Fun,
    Trust,
    Pride,
    Facts,
    Warn,
    Captain,
    Fight,
    Revenge
}

public record PastTalk(DateTime Date, KickoffTalkType Type);

/// <summary>
/// Difference = own strength compared with the opponent, home advantage included.
/// Mood = wins minus defeats in the last three matches. IsDecisive = cup round without a second chance.
/// Leadership = what the captain is worth, -1 to 1. LostLast = lost the last match against this opponent this season.
/// </summary>
public record KickoffSituation(double Difference, int Mood, bool IsDecisive, bool IsDerby = false, bool IsHome = false, double Leadership = 0,
    bool LostLast = false);

/// <summary>Bonus for a win in the next match only.</summary>
public record WinBonus(long Amount, double Morale);

/// <summary>Talk and bonus before a match. Both help a little for this match only and wear off when they are repeated.</summary>
public static class KickoffTalks
{
    // Morale of a talk that fits perfectly
    private const double TalkMorale = 0.025;
    private const double TalkWear = 0.6;
    private const int RememberedTalks = 5;
    private const double BonusWear = 0.7;
    private const int BonusMemoryDays = 35;

    // Share of the wages per season
    private static readonly (double Share, double Morale)[] BonusLevels = [(0.0004, 0.01), (0.0008, 0.02), (0.0015, 0.03)];

    /// <summary>1 = exactly the right words, -1 = completely wrong.</summary>
    public static double GetFit(KickoffTalkType type, KickoffSituation situation) => Math.Clamp(type switch
    {
        KickoffTalkType.Calm      => situation.IsDecisive ? 0.9 : Math.Abs(situation.Difference) < 0.5 ? 0.5 : 0.2,
        KickoffTalkType.Encourage => 0.3 - situation.Difference * 0.6,
        KickoffTalkType.Pressure  => situation.Difference * 0.7,
        KickoffTalkType.Anger     => situation.Mood <= -2 ? 1.0 : situation.Mood == -1 ? 0.3 : -0.7,
        KickoffTalkType.Trust     => situation.Mood < 0 ? 0.7 : situation.Mood >= 2 ? -0.1 : 0.25,
        KickoffTalkType.Pride     => situation.IsDerby ? 0.9 : situation.IsHome ? 0.35 : -0.2,
        // Never brilliant and never wrong
        KickoffTalkType.Facts     => Math.Abs(situation.Difference) < 0.8 ? 0.5 : 0.25,
        KickoffTalkType.Warn      => situation.Difference < 0.3 ? -0.5 : 0.3 + Math.Max(0, situation.Mood) * 0.25,
        KickoffTalkType.Captain   => situation.Leadership * 0.8,
        KickoffTalkType.Fight     => 0.5 - Math.Abs(situation.Difference) * 0.3 + (situation.IsDerby ? 0.3 : 0),
        KickoffTalkType.Revenge   => situation.LostLast ? 0.8 : -0.5,
        _                         => situation.Mood * 0.4 - (situation.IsDecisive ? 0.6 : 0)
    }, -1.0, 1.0);

    /// <summary>Morale for this match and how the team reacts.</summary>
    public static (double Morale, string Text) Give(TransferState state, KickoffTalkType type, KickoffSituation situation, DateTime today, Random random)
    {
        double fit = Math.Clamp(GetFit(type, situation) + (random.NextDouble() - 0.5) * 0.5, -1, 1);
        int used = state.KickoffTalks.Count(t => t.Type == type && t.Date.Date != today.Date);
        // Wrong words stay wrong
        if (fit > 0) fit *= Math.Pow(TalkWear, used);
        double talent = state.Career.Skills.GetEffect(ManagerSkill.Motivation);
        fit = Math.Clamp(fit * (fit > 0 ? 1 + talent * 0.3 : 1 - talent * 0.3), -1, 1.3);

        state.KickoffTalks.RemoveAll(t => t.Date.Date == today.Date);
        state.KickoffTalks.Add(new PastTalk(today.Date, type));
        if (state.KickoffTalks.Count > RememberedTalks) state.KickoffTalks.RemoveRange(0, state.KickoffTalks.Count - RememberedTalks);

        string text = fit switch
        {
            > 0.5   => Tr.T("The team can hardly wait for the kick-off."),
            > 0.15  => Tr.T("The team nods and claps."),
            > -0.15 => used > 1 ? Tr.T("The team knows this speech by heart.") : Tr.T("The team listens and ties its boots."),
            > -0.5  => Tr.T("Some players look at the floor."),
            _       => Tr.T("The team looks shocked. These were the wrong words.")
        };
        return (1 + fit * TalkMorale, text);
    }

    /// <summary>Possible bonuses from small to big, with the effect that is left after the last ones.</summary>
    public static List<WinBonus> GetBonuses(TransferState state, Team team, DateTime today)
    {
        int used = state.WinBonuses.Count(d => d.Date < today.Date && (today.Date - d.Date).TotalDays <= BonusMemoryDays);
        return BonusLevels.Select(level => new WinBonus(PlayerMarket.Round(ClubFinances.GetWages(team) * level.Share),
            level.Morale * Math.Pow(BonusWear, used))).ToList();
    }

    /// <summary>Call this at the kick-off, also a bonus that is not paid later wears off.</summary>
    public static void Promise(TransferState state, DateTime today)
    {
        state.WinBonuses.RemoveAll(d => d.Date == today.Date || (today.Date - d.Date).TotalDays > BonusMemoryDays);
        state.WinBonuses.Add(today.Date);
    }
}
