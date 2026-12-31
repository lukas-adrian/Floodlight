using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Floodlight.Core.Models;
using System;

namespace Floodlight.Core.Services;

public class ConfigService
{
    private readonly GameConfig _defaultConfig;
    private readonly ConcurrentDictionary<string, GameConfig> _configCache = new();

    public ConfigService()
    {
        _defaultConfig = new GameConfig();
        string mainConfigPath = PathService.MatchConfigFilePath;
        if (File.Exists(mainConfigPath))
        {
            ApplyConfigPatch(_defaultConfig, mainConfigPath);
        }
        else
        {
            Console.WriteLine($"[Config] WARNING: Main game_config.json not found at '{mainConfigPath}'. Using hardcoded defaults.");
        }
    }

    public GameConfig GetConfigForLeague(string countryCode, int tier)
    {
        string cacheKey = $"{countryCode.ToLower()}_tier_{tier}";

        return _configCache.GetOrAdd(cacheKey, key =>
        {
            var finalConfig = new GameConfig();
            CopyConfig(finalConfig, _defaultConfig);

            string tierConfigPath = Path.Combine( PathService.MatchConfigFolderPath, countryCode.ToUpper(), $"division_{tier}.json");
            if (File.Exists(tierConfigPath))
            {
                ApplyConfigPatch(finalConfig, tierConfigPath);
            }

            return finalConfig;
        });
    }

    private void ApplyConfigPatch(GameConfig baseConfig, string filePath)
    {
        try
        {
            string json = File.ReadAllText(filePath);
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.TryGetProperty(nameof(GameConfig.TotalChancesInMatch), out var val)) baseConfig.TotalChancesInMatch = val.GetInt32();
                if (root.TryGetProperty(nameof(GameConfig.ShotOnTargetChance), out val)) baseConfig.ShotOnTargetChance = val.GetDouble();
                if (root.TryGetProperty(nameof(GameConfig.BaseSaveChance), out val)) baseConfig.BaseSaveChance = val.GetDouble();
                if (root.TryGetProperty(nameof(GameConfig.RatioDampeningExponent), out val)) baseConfig.RatioDampeningExponent = val.GetDouble();
                if (root.TryGetProperty(nameof(GameConfig.BaseFinishingChance), out val)) baseConfig.BaseFinishingChance = val.GetDouble();
                if (root.TryGetProperty(nameof(GameConfig.FinishingModifier), out val)) baseConfig.FinishingModifier = val.GetDouble();
                if (root.TryGetProperty(nameof(GameConfig.MaxStrengthRatio), out val)) baseConfig.MaxStrengthRatio = val.GetDouble();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Config] ERROR reading or parsing {filePath}: {ex.Message}");
        }
    }

    private void CopyConfig(GameConfig target, GameConfig source)
    {
        target.TotalChancesInMatch = source.TotalChancesInMatch;
        target.ShotOnTargetChance = source.ShotOnTargetChance;
        target.BaseSaveChance = source.BaseSaveChance;
        target.LuckyGoalChance = source.LuckyGoalChance;
        target.VarianceFactor = source.VarianceFactor;
        target.RatioDampeningExponent = source.RatioDampeningExponent;
        target.HomeAdvantageMultiplier = source.HomeAdvantageMultiplier;
        target.PossessionBaseConstant = source.PossessionBaseConstant;
        target.MercyRuleThreshold = source.MercyRuleThreshold;
        target.MercyRuleAttackPenalty = source.MercyRuleAttackPenalty;
        target.BaseFinishingChance = source.BaseFinishingChance;
        target.FinishingModifier = source.FinishingModifier;
        target.MaxStrengthRatio = source.MaxStrengthRatio;
    }
}
