using System;

namespace Floodlight.Core;

public static class GameSettings
{
    /// <summary>
    /// The official start date of the game simulation.
    /// All age calculations will be based on this date.
    /// </summary>
    public static readonly DateTime StartDate = new DateTime(2024, 8, 1);
}
