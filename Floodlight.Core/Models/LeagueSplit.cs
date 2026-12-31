using System.ComponentModel.DataAnnotations;

namespace Floodlight.Core.Models;

/// <summary>
/// The league is divided after the usual matches: the best play a championship round, the others a relegation round.
/// Leagues without an entry play on in one table.
/// </summary>
public class LeagueSplit
{
    [Key]
    public int Id { get; set; }
    public int LeagueId { get; set; }

    // Teams of the championship round, all others play the relegation round
    public int GroupSize { get; set; }

    // Rounds within the group: 1 = one match against everybody, 2 = home and away
    public int Rounds { get; set; }

    // Half of the points is lost when the league is divided, rounded down
    public bool HalvePoints { get; set; }
}
