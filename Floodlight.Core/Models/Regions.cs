using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Floodlight.Core.Models;

/// <summary>A parallel division with a region. Teams that are promoted or relegated join the division of their region.</summary>
public class LeagueRegion
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int LeagueId { get; set; }

    // Parallel division above, null if there is only one or none
    public int? ParentLeagueId { get; set; }

    // The lowest divisions may change their size, because no other division can balance them
    public int MinTeams { get; set; }
    public int MaxTeams { get; set; }
}

/// <summary>Where a club comes from.</summary>
public class TeamRegion
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int TeamId { get; set; }

    // Lowest division of its region, the higher ones follow from LeagueRegion
    public int LeagueId { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    // Clubs from the editor can have a region without a place on the map
    [NotMapped]
    public bool IsKnown => Latitude != 0 || Longitude != 0;

    /// <summary>Distance in km, exact enough within a country.</summary>
    public double GetDistance(double latitude, double longitude)
    {
        const double KmPerDegree = 111;
        double height = (latitude - Latitude) * KmPerDegree;
        double width = (longitude - Longitude) * KmPerDegree * Math.Cos(Latitude * Math.PI / 180);
        return Math.Sqrt(height * height + width * width);
    }
}
