using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Match note of a player from 1.0 (terrible) to 10.0 (world class), 6.0 is average.
/// Used live, on the result screen and when the match is written to the database.
/// </summary>
public static class MatchNoteCalculator
{
    // As in Anstoss 3: a few minutes say nothing about a substitute
    public const int MinutesForNote = 23;

    /// <summary>A substitute gets his note later. With a red card he has earned one at once.</summary>
    public static bool HasNote(PlayerMatchSlot slot) =>
        slot.MinutesPlayed > 0 && (!slot.CameOn || slot.RedCard || slot.MinutesPlayed >= MinutesForNote);

    public static double Calculate(LiveMatchState state, SquadMatchState squad, PlayerMatchSlot slot)
    {
        bool isHome = ReferenceEquals(squad, state.Home);
        var opponent = isHome ? state.Away : state.Home;

        // Strength compared to the opponent, a tired player falls behind
        double own = slot.Player.CalculateMatchRating(slot.AssignedPosition) * slot.FitnessFactor;
        double other = opponent.PitchPlayers
            .Where(p => p.IsOnPitch)
            .Select(p => p.Player.CalculateMatchRating(p.AssignedPosition))
            .DefaultIfEmpty(own)
            .Average();
        double strength = Math.Clamp((own - other) * 0.2, -1.0, 1.0);

        // A bad day must be visible, otherwise the note is no help for a substitution
        double dayForm = (slot.DayForm - 1.0) * 6.0;

        int goalDifference = isHome
            ? state.HomeGoals - state.AwayGoals
            : state.AwayGoals - state.HomeGoals;
        double result = Math.Clamp(goalDifference * 0.2, -0.6, 0.6);

        // Strength, form of the day and result only count fully after half an hour on the pitch
        double presence = Math.Min(1.0, slot.MinutesPlayed / 30.0);

        double note = 6.0 + (strength + dayForm + result) * presence + slot.ActionScore;
        note += slot.Goals * 1.0;
        note += slot.Assists * 0.5;
        note -= slot.YellowCards * 0.5;
        if (slot.RedCard) note -= 1.5;

        return Math.Clamp(Math.Round(note, 1), 1.0, 10.0);
    }
}
