using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Models;

public enum FanPrices
{
    Usual,
    Cheap,
    Expensive
}

/// <summary>What the club sells to its fans, part of ClubStadium.</summary>
public class FanShop
{
    public FanPrices Prices { get; set; }
    // Year in which the season of these numbers starts
    public int Year { get; set; }
    public Dictionary<string, int> Sold { get; set; } = new();
    // Per id of the player on the shirt
    public Dictionary<int, int> Shirts { get; set; } = new();
    public double Profit { get; set; }
    // Null before the first full season
    public double? LastProfit { get; set; }
}

public class FanArticle
{
    public string Id { get; set; } = "";
    public double Price { get; set; }
    public double Margin { get; set; } = 0.5;
    public double Share { get; set; }
    public int MinFans { get; set; }
    public List<int> Months { get; set; } = new();
    public bool IsShirt { get; set; }
    public string En { get; set; } = "";
    public string De { get; set; } = "";

    [JsonIgnore] public string Name => Strings.Culture?.TwoLetterISOLanguageName == "de" && De != "" ? De : En;
}

/// <summary>From fan_articles.json.</summary>
public class FanArticleRules
{
    public class Level
    {
        public double Profit { get; set; } = 1;
        public double Pieces { get; set; } = 1;
        public double Mood { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip
    };

    public double WithShop { get; set; } = 8;
    public double WithoutShop { get; set; } = 2;
    public List<double> Months { get; set; } = new();
    public Level Cheap { get; set; } = new();
    public Level Expensive { get; set; } = new();
    public List<FanArticle> Articles { get; set; } = new();

    public Level Get(FanPrices prices) => prices switch { FanPrices.Cheap => Cheap, FanPrices.Expensive => Expensive, _ => new Level() };

    /// <summary>A mistake in the file must not stop the game, then only shirts are sold.</summary>
    public static FanArticleRules Load(string path)
    {
        FanArticleRules? rules = null;
        try
        {
            rules = JsonSerializer.Deserialize<FanArticleRules>(File.ReadAllText(path), Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
        }
        rules ??= new FanArticleRules();
        rules.Articles.RemoveAll(a => a.Price <= 0 || a.Margin <= 0 || a.Share <= 0);
        if (rules.Articles.Count == 0) rules.Articles.Add(new FanArticle { Id = "shirt", Price = 80, Margin = 0.3, Share = 1, IsShirt = true, En = "Shirt", De = "Trikot" });
        return rules;
    }
}
