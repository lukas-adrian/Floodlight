using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

/// <summary>One sentence of kickoff_talks.json.</summary>
public class KickoffQuote
{
    public KickoffTalkType Type { get; set; }
    public string When { get; set; } = "";
    public string Only { get; set; } = "";
    public string En { get; set; } = "";
    public string De { get; set; } = "";

    public string Text => Strings.Culture?.TwoLetterISOLanguageName == "de" && De != "" ? De : En;
}

/// <summary>A sentence the manager could have said.</summary>
public record ShownQuote(DateTime Date, KickoffTalkType Type, string En);

/// <summary>The words for the talk before the match. They only sound different, the kind of talk decides about the effect.</summary>
public static class KickoffQuotes
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    // About the last six matches
    private const int Remembered = 400;

    public static List<KickoffQuote> Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<KickoffQuote>>(File.ReadAllText(path), Options) ?? [] : [];
        }
        catch (JsonException ex)
        {
            Console.WriteLine($"{Path.GetFileName(path)}: {ex.Message}");
            return [];
        }
    }

    /// <summary>What fits to this match: derby, decisive, home, away, favourite, underdog, winning, losing, revenge.</summary>
    public static HashSet<string> GetTags(KickoffSituation situation, bool isDerby, bool? isHome)
    {
        var tags = new HashSet<string>();
        if (isDerby) tags.Add("derby");
        if (situation.IsDecisive) tags.Add("decisive");
        if (isHome is { } home) tags.Add(home ? "home" : "away");
        if (situation.Difference >= 0.8) tags.Add("favourite");
        if (situation.Difference <= -0.8) tags.Add("underdog");
        if (situation.Mood >= 2) tags.Add("winning");
        if (situation.Mood <= -2) tags.Add("losing");
        if (situation.LostLast) tags.Add("revenge");
        return tags;
    }

    /// <summary>
    /// Several sentences of one kind to choose from. On the same day always the same ones, and those that were shown
    /// longest ago come first. Up to half of them fit to such a match only, derby and decisive matches before the others.
    /// </summary>
    public static List<string> Pick(IReadOnlyList<KickoffQuote> quotes, KickoffTalkType type, IReadOnlySet<string> tags, bool isLeague,
        DateTime today, List<ShownQuote> shown, Random random, int count)
    {
        var fitting = quotes.Where(q => q.Type == type && (q.Only == "" || q.Only == "league" && isLeague) && (q.When == "" || tags.Contains(q.When))).ToList();
        var todays = shown.Where(s => s.Date == today.Date && s.Type == type).Select(s => fitting.Find(q => q.En == s.En)).OfType<KickoffQuote>().ToList();
        if (todays.Count > 0) return todays.Select(q => q.Text).ToList();

        // Never heard = -1
        var sorted = fitting.OrderBy(q => shown.FindLastIndex(s => s.Type == type && s.En == q.En)).ToList();
        // Same age in random order
        sorted = sorted.GroupBy(q => shown.FindLastIndex(s => s.Type == type && s.En == q.En)).SelectMany(g => g.OrderBy(_ => random.Next())).ToList();
        var special = sorted.Where(q => q.When != "").OrderByDescending(q => q.When is "derby" or "decisive").Take(count / 2).ToList();
        var usual = sorted.Where(q => q.When == "").Take(count - special.Count);
        var picked = special.Concat(usual).ToList();
        picked.AddRange(sorted.Except(picked).Take(count - picked.Count).ToList());

        shown.RemoveAll(s => s.Date == today.Date && s.Type == type);
        shown.AddRange(picked.Select(q => new ShownQuote(today.Date, type, q.En)));
        if (shown.Count > Remembered) shown.RemoveRange(0, shown.Count - Remembered);
        return picked.Select(q => q.Text).ToList();
    }
}
