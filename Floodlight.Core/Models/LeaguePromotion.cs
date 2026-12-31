using System.ComponentModel.DataAnnotations;

namespace Floodlight.Core.Models;

/// <summary>
/// How teams leave a league upwards. How many go down is part of the LeagueRules of the league above.
/// Leagues of the same country and tier are parallel divisions.
/// </summary>
public class LeaguePromotion
{
    [Key]
    public int Id { get; set; }
    public int LeagueId { get; set; }

    public int PromotionSpots { get; set; }

    // Places behind the promoted teams that play for one more promotion
    public int PlayoffSpots { get; set; }

    // The winner of the playoff has to beat the team on the playoff spot of the league above
    public bool PlayoffAgainstUpperLeague { get; set; }
}
