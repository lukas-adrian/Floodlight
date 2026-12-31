using System.Text.Json;
using System.Text.Json.Nodes;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Values of the engine for a match: first game_config.json for everybody, then Countries/de.json for the country and
/// DE/division_2.json for one league of it. A file only needs the values that differ, what is missing stays as it is.
/// </summary>
public static class GameConfigResolver
{
    private static readonly JsonSerializerOptions _opts = new() { PropertyNameCaseInsensitive = true };

    public static GameConfig Resolve(string? countryCode, int? divisionTier)
    {
        var config = GameConfig.LoadGameGeneralConfig();

        if (countryCode is not null)
        {
            Patch(config, Path.Combine(PathService.MatchConfigFolderPath, "Countries", $"{countryCode.ToLowerInvariant()}.json"));
            if (divisionTier is not null)
                Patch(config, Path.Combine(PathService.MatchConfigFolderPath, countryCode.ToUpperInvariant(), $"division_{divisionTier}.json"));
        }

        return config;
    }

    private static void Patch(GameConfig config, string path)
    {
        if (!File.Exists(path)) return;

        try
        {
            var node = JsonNode.Parse(File.ReadAllText(path));
            if (node is not JsonObject obj) return;

            if (obj[nameof(GameConfig.TotalChancesInMatch)] is JsonNode v1)
                config.TotalChancesInMatch = v1.GetValue<int>();
            if (obj[nameof(GameConfig.ShotOnTargetChance)] is JsonNode v2)
                config.ShotOnTargetChance = v2.GetValue<double>();
            if (obj[nameof(GameConfig.BaseSaveChance)] is JsonNode v3)
                config.BaseSaveChance = v3.GetValue<double>();
            if (obj[nameof(GameConfig.LuckyGoalChance)] is JsonNode v4)
                config.LuckyGoalChance = v4.GetValue<double>();
            if (obj[nameof(GameConfig.VarianceFactor)] is JsonNode v5)
                config.VarianceFactor = v5.GetValue<double>();
            if (obj[nameof(GameConfig.RatioDampeningExponent)] is JsonNode v6)
                config.RatioDampeningExponent = v6.GetValue<double>();
            if (obj[nameof(GameConfig.MaxStrengthRatio)] is JsonNode v7)
                config.MaxStrengthRatio = v7.GetValue<double>();
            if (obj[nameof(GameConfig.BaseFinishingChance)] is JsonNode v8)
                config.BaseFinishingChance = v8.GetValue<double>();
            if (obj[nameof(GameConfig.FinishingModifier)] is JsonNode v9)
                config.FinishingModifier = v9.GetValue<double>();
            if (obj[nameof(GameConfig.HomeAdvantageMultiplier)] is JsonNode v10)
                config.HomeAdvantageMultiplier = v10.GetValue<double>();
            if (obj[nameof(GameConfig.PossessionBaseConstant)] is JsonNode v11)
                config.PossessionBaseConstant = v11.GetValue<double>();
            if (obj[nameof(GameConfig.MercyRuleThreshold)] is JsonNode v12)
                config.MercyRuleThreshold = v12.GetValue<int>();
            if (obj[nameof(GameConfig.MercyRuleAttackPenalty)] is JsonNode v13)
                config.MercyRuleAttackPenalty = v13.GetValue<double>();
            if (obj[nameof(GameConfig.DesperationTimeThreshold)] is JsonNode v14)
                config.DesperationTimeThreshold = v14.GetValue<double>();
            if (obj[nameof(GameConfig.DesperationGoalThreshold)] is JsonNode v15)
                config.DesperationGoalThreshold = v15.GetValue<int>();
            if (obj[nameof(GameConfig.DesperationAttackBonus)] is JsonNode v16)
                config.DesperationAttackBonus = v16.GetValue<double>();
            if (obj[nameof(GameConfig.DesperationDefensePenalty)] is JsonNode v17)
                config.DesperationDefensePenalty = v17.GetValue<double>();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[GameConfigResolver] Failed to patch from {path}: {ex.Message}");
        }
    }
}