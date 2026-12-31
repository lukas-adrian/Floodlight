// SquadSlot.cs
namespace Floodlight.Core.Models;

public class SquadSlot
{
    public Player Player { get; }
    public Position AssignedPosition { get; }
    
    public double RatingScale { get; init; } = 1.0;

    // Tiredness and form of the day, 1.0 = fresh on a normal day
    public double PerformanceFactor { get; init; } = 1.0;

    /// <summary>Match rating on the assigned position, changed by tiredness and form of the day.</summary>
    public double CurrentRating => Player.CalculateMatchRating(AssignedPosition) * PerformanceFactor;

    public SquadSlot(Player player, Position assignedPosition)
    {
        Player = player;
        AssignedPosition = assignedPosition;
    }
}