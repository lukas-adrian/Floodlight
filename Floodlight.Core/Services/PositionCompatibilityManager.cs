using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

public class PositionCompatibilityRule
{
    public string Natural { get; set; }
    public string Assigned { get; set; }
    public double Multiplier { get; set; }
}

public static class PositionCompatibilityManager
{
    private static List<PositionCompatibilityRule> _rules = new();
    private static bool _isLoaded = false;

    // The engines ask for this all the time, so the rules are resolved only once
    private static double[,]? _multipliers;

    public static void LoadRules(string filePath)
    {
        if (!File.Exists(filePath))
        {
            Console.WriteLine($"[Warning] Position compatibility file not found: {filePath}");
            return;
        }

        try
        {
            var json = File.ReadAllText(filePath);
            _rules = JsonSerializer.Deserialize<List<PositionCompatibilityRule>>(json) ?? new();
            _isLoaded = true;
            _multipliers = BuildMultipliers();
            //Console.WriteLine($"Loaded {_rules.Count} position compatibility rules.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Error] Failed to load position compatibility rules: {ex.Message}");
        }
    }

    public static double GetMultiplier(Position natural, Position assigned)
    {
        if (natural == assigned) return 1.0;
        // Default fallback if not loaded
        return _multipliers == null ? 0.35 : _multipliers[(int)natural, (int)assigned];
    }

    private static double[,] BuildMultipliers()
    {
        var positions = Enum.GetValues<Position>();
        var table = new double[positions.Length, positions.Length];
        foreach (var natural in positions)
        {
            foreach (var assigned in positions)
                table[(int)natural, (int)assigned] = FindMultiplier(natural, assigned);
        }
        return table;
    }

    private static double FindMultiplier(Position natural, Position assigned)
    {
        string natStr = natural.ToString();
        string assStr = assigned.ToString();

        // 1. Exact Match
        var rule = _rules.FirstOrDefault(r => r.Natural == natStr && r.Assigned == assStr);
        if (rule != null) return rule.Multiplier;

        // 2. Wildcard "Any" for Natural (e.g., Any -> GK)
        rule = _rules.FirstOrDefault(r => r.Natural == "Any" && r.Assigned == assStr);
        if (rule != null) return rule.Multiplier;

        // 3. Wildcard "Any" for Assigned (e.g., GK -> Any)
        rule = _rules.FirstOrDefault(r => r.Natural == natStr && r.Assigned == "Any");
        if (rule != null) return rule.Multiplier;

        // 4. Default Fallback
        return 0.35;
    }
}
