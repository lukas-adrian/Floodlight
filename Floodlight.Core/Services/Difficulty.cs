using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

public enum DifficultyLevel
{
    Easy,
    Normal,
    Hard
}

/// <summary>How well the computer clubs work. Nobody gets stronger players, more money or luck in a match.</summary>
public static class Difficulty
{
    /// <summary>From the settings of the player.</summary>
    public static DifficultyLevel Level { get; set; } = DifficultyLevel.Normal;

    /// <summary>Motivation in a computer club, above the normal one it makes the players stronger.</summary>
    public static double GetMotivation() => PlayerFitness.NeutralMotivation + (Level == DifficultyLevel.Hard ? 10 : 0);

    /// <summary>A club chooses one of its best formations, 0 = any formation.</summary>
    public static int GoodFormations => Level switch { DifficultyLevel.Easy => 0, DifficultyLevel.Hard => 1, _ => 3 };

    // Not every club has good trainers
    private const double ClubSpread = 1.5;

    /// <summary>Form that the training of a computer club keeps up, the own team reaches 15 and more.</summary>
    public static double GetForm(Team team)
    {
        double training = Level switch
        {
            DifficultyLevel.Easy => 0,
            DifficultyLevel.Hard => 8,
            _                    => 5.5
        };
        if (training == 0) return PlayerFitness.NeutralForm;
        // Always the same for a club
        return PlayerFitness.NeutralForm + training + (new Random(team.Id * 31 + 7).NextDouble() * 2 - 1) * ClubSpread;
    }
}
