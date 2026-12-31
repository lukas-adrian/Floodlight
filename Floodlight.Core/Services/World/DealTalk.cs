namespace Floodlight.Core.Services.World;

public enum DealAnswer
{
    // The partner takes the demand as the new offer, it still has to be signed
    Agreed,
    // A better offer, but not as much as demanded
    Countered,
    // The last offer stands, there is nothing more to talk about
    LastWord,
    Left
}

/// <summary>Negotiation with sponsors and stations. All amounts are the expected money of one season.</summary>
public static class DealTalk
{
    // At this patience the partner has said the last word
    public const int LastWord = 1;
    // So much over the limit is an insult
    private const double Absurd = 1.3;

    // Usual first demand: more than the offer, but not so much that anybody would be offended
    private const double FirstDemand = 1.1;

    /// <summary>What the player could ask for at first. 0 stays 0, the partner does not want this bonus.</summary>
    public static long GetFirstDemand(long offer) => Math.Max(offer, PlayerMarket.Round(offer * FirstDemand));

    public static int GetPatience(Random random) => random.Next(4, 7);

    /// <summary>target = expected money of the new offer. isRisky = the player wants bonuses that could ruin the partner.</summary>
    public static (DealAnswer Answer, double Target, int Patience) Demand(double asked, double present, double limit, int patience, bool isRisky)
    {
        if (asked <= present && !isRisky) return (DealAnswer.Agreed, asked, patience);
        if (patience <= LastWord) return (DealAnswer.LastWord, present, patience);
        if (asked <= limit && !isRisky) return (DealAnswer.Agreed, asked, patience - 1);

        bool isAbsurd = isRisky || asked > limit * Absurd;
        patience -= isAbsurd ? 2 : 1;
        if (patience < LastWord) return (DealAnswer.Left, 0, 0);
        return (DealAnswer.Countered, present + Math.Max(0, limit - present) / 2, patience);
    }
}
