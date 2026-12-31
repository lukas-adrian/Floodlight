using System.Text.Json;
using Floodlight.Core.Services;

namespace Floodlight.Core.Models;

public class GameConfig
{
    // --- Simulation Model ---
    public int TotalChancesInMatch { get; set; } = 22;
    public double ShotOnTargetChance { get; set; } = 0.38;
    public double BaseSaveChance { get; set; } = 0.70;
    public double LuckyGoalChance { get; set; } = 0.03;
    public double VarianceFactor { get; set; } = 0.15;
    public double RatioDampeningExponent { get; set; } = 0.85;
    
    /// <summary>
    /// The maximum advantage an attacker can have over a defender in a single chance.
    /// Prevents extreme blowouts in lower leagues with large skill gaps.
    /// </summary>
    public double MaxStrengthRatio { get; set; } = 1.8;

    public double BaseFinishingChance { get; set; } = 0.72;
    public double FinishingModifier { get; set; } = 0.18;

    // --- General Modifiers ---
    public double HomeAdvantageMultiplier { get; set; } = 1.15;
    public double PossessionBaseConstant { get; set; } = 50.0;
    
    // ... (other properties remain)
    public int MercyRuleThreshold { get; set; } = 3;
    public double MercyRuleAttackPenalty { get; set; } = 0.5;
    public double DesperationTimeThreshold { get; set; } = 0.80;
    public int DesperationGoalThreshold { get; set; } = 2;
    public double DesperationAttackBonus { get; set; } = 0.0;
    public double DesperationDefensePenalty { get; set; } = 0.0;

    public static GameConfig LoadGameGeneralConfig()
    {
        try
        {
            string globalPath = PathService.MatchConfigFilePath;
            if (File.Exists(globalPath))
            {
                string json = File.ReadAllText(globalPath);
                return JsonSerializer.Deserialize<GameConfig>(json) ?? new GameConfig();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading game config: {ex.Message}");
        }

        return new GameConfig();
    }
}
