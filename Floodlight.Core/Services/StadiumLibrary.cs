using System.Collections.Generic;
using Floodlight.Core.Models.Stadium;

namespace Floodlight.Core.Services;

public static class StadiumLibrary
{
    public static List<Stadium> GetDefaultStadiums()
    {
        var stadiums = new List<Stadium>();

        // --- Stadium 1: "Old City Park" - An old, mismatched English-style ground ---
        var oldPark = new Stadium
        {
            Name = "Old City Park",
            HasRunningTrack = false,
            PrimaryColor = "#003366", // Dark Blue
            ConcreteTexture = ConcreteTexture.Weathered,
            FloodlightType = FloodlightType.CornerPylons,
            GoalPostType = GoalPostType.Square,
            ScoreboardType = ScoreboardType.Manual,
            Segments =
            {
                // North Stand (Main Stand)
                new StadiumSegment { Location = SegmentLocation.North, Type = SegmentType.Seating, RowCount = 30, Capacity = 3000, IsCovered = true, RoofMaterial = RoofMaterial.Wood, HasSupportPillars = true, InclineAngle = 28 },
                // South Stand (Away End)
                new StadiumSegment { Location = SegmentLocation.South, Type = SegmentType.Standing, RowCount = 40, Capacity = 4000, IsCovered = false, InclineAngle = 35 },
                // East Stand (Newer)
                new StadiumSegment { Location = SegmentLocation.East, Type = SegmentType.Seating, RowCount = 25, Capacity = 2500, IsCovered = true, RoofMaterial = RoofMaterial.Metal, HasSupportPillars = false, InclineAngle = 26 },
                // West Stand (VIP)
                new StadiumSegment { Location = SegmentLocation.West, Type = SegmentType.VIP, RowCount = 15, Capacity = 500, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 20 },
                // Corners (unfilled)
                new StadiumSegment { Location = SegmentLocation.NorthEast },
                new StadiumSegment { Location = SegmentLocation.NorthWest },
                new StadiumSegment { Location = SegmentLocation.SouthEast },
                new StadiumSegment { Location = SegmentLocation.SouthWest },
            }
        };
        oldPark.ExtendedData["FenceHeight"] = 2.5f;
        stadiums.Add(oldPark);

        // --- Stadium 2: "The Modern Arena" - A new, clean, all-seater stadium ---
        var modernArena = new Stadium
        {
            Name = "The Modern Arena",
            HasRunningTrack = false,
            PrimaryColor = "#DD0000", // Red
            ConcreteTexture = ConcreteTexture.Modern,
            FloodlightType = FloodlightType.RoofIntegrated,
            GoalPostType = GoalPostType.Round,
            ScoreboardType = ScoreboardType.VideoWall,
            Segments =
            {
                new StadiumSegment { Location = SegmentLocation.North, Type = SegmentType.Seating, RowCount = 40, Capacity = 8000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                new StadiumSegment { Location = SegmentLocation.South, Type = SegmentType.Seating, RowCount = 40, Capacity = 8000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                new StadiumSegment { Location = SegmentLocation.East, Type = SegmentType.Seating, RowCount = 40, Capacity = 10000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                new StadiumSegment { Location = SegmentLocation.West, Type = SegmentType.VIP, RowCount = 40, Capacity = 4000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                // Bowl corners
                new StadiumSegment { Location = SegmentLocation.NorthEast, Type = SegmentType.Seating, RowCount = 40, Capacity = 2000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                new StadiumSegment { Location = SegmentLocation.NorthWest, Type = SegmentType.Seating, RowCount = 40, Capacity = 2000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                new StadiumSegment { Location = SegmentLocation.SouthEast, Type = SegmentType.Seating, RowCount = 40, Capacity = 2000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
                new StadiumSegment { Location = SegmentLocation.SouthWest, Type = SegmentType.Seating, RowCount = 40, Capacity = 2000, IsCovered = true, RoofMaterial = RoofMaterial.Glass, HasSupportPillars = false, InclineAngle = 30 },
            }
        };
        modernArena.ExtendedData["HasUndersoilHeating"] = true;
        stadiums.Add(modernArena);

        // --- Stadium 3: "Olympia Park" - A multi-purpose bowl with a running track ---
        var olympiaPark = new Stadium
        {
            Name = "Olympia Park",
            HasRunningTrack = true,
            PrimaryColor = "#FDB913", // Yellow
            ConcreteTexture = ConcreteTexture.Modern,
            FloodlightType = FloodlightType.RoofIntegrated,
            GoalPostType = GoalPostType.Round,
            ScoreboardType = ScoreboardType.DigitalClock,
            Segments =
            {
                // A single, continuous bowl
                new StadiumSegment { Location = SegmentLocation.North, Type = SegmentType.Seating, RowCount = 50, Capacity = 75000, IsCovered = true, RoofMaterial = RoofMaterial.Metal, HasSupportPillars = false, InclineAngle = 22 },
            }
        };
        olympiaPark.ExtendedData["SafetyGap"] = 15.0f; // Extra space for the track
        stadiums.Add(olympiaPark);

        return stadiums;
    }
}
