using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services;

/// <summary>
/// The assistant coach tells during the match who has a bad day or is worn out. He never names a substitute,
/// that remains the decision of the manager. quality: -1 (one star) to 1 (five stars).
/// </summary>
public class AssistantCoach(string name, double quality, Random random)
{
    // Below this form of the day he speaks up
    private const double BadDay = 0.79;
    // Who has a decent note does not play badly for the eyes of anybody
    private const double DecentNote = 6.0;
    private const double WornOut = 0.77;
    private const int LastMinute = 80;
    // Later on everybody is tired
    private const int LastMinuteForLegs = 70;

    // How wrong he is about somebody, the same for the whole match
    private readonly Dictionary<int, double> _errors = new();
    private bool _hasSpokenAboutForm;
    private bool _hasSpokenAboutLegs;

    // A good one sees it before half time, a bad one after an hour
    private int FirstMinute => (int)(45 - quality * 15);

    /// <summary>Null most of the time, at most one word about the form and one about tired legs in a match.</summary>
    public string? GetTip(LiveMatchState state, SquadMatchState squad)
    {
        if (state.CurrentMinute < FirstMinute || state.CurrentMinute > LastMinute || squad.SubstitutionsUsed >= squad.MaxSubstitutions) return null;
        var players = squad.PitchPlayers.Where(p => p is { IsOnPitch: true, IsInjured: false } && MatchNoteCalculator.HasNote(p)).ToList();
        if (!_hasSpokenAboutForm && players.Where(p => p.Goals == 0 && MatchNoteCalculator.Calculate(state, squad, p) < DecentNote)
                .MinBy(GetImpression) is { } weak && GetImpression(weak) < BadDay)
        {
            _hasSpokenAboutForm = true;
            return Say(random.Next(3) switch
            {
                0 => Tr.F($"{weak.Player.ShortName} is having a bad day. I would think about a substitution."),
                1 => Tr.F($"Nothing works for {weak.Player.ShortName} today. Fresh legs would help us there."),
                _ => Tr.F($"{weak.Player.ShortName} is not in the match at all. Maybe we should react.")
            });
        }
        if (!_hasSpokenAboutLegs && state.CurrentMinute <= LastMinuteForLegs && players.Where(p => p.Player.Position != Position.GK).MaxBy(p => p.Fatigue) is { } tired && tired.Fatigue > WornOut)
        {
            _hasSpokenAboutLegs = true;
            return Say(Tr.F($"{tired.Player.ShortName} is worn out, that will not last until the end."));
        }
        return null;
    }

    private string Say(string text) => $"{name}: „{text}“";

    private double GetImpression(PlayerMatchSlot slot)
    {
        if (!_errors.TryGetValue(slot.Player.Id, out double error))
            _errors[slot.Player.Id] = error = (random.NextDouble() - random.NextDouble()) * (0.08 - quality * 0.06);
        return slot.DayForm + error;
    }
}
