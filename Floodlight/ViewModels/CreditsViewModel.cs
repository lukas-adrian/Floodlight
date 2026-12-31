using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Floodlight.Core.Services;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

public record CreditEntry(string Name, string Author, string License, string? Link = null)
{
    public string Text => Author + "  ·  " + License;
}

public record CreditGroup(string Title, List<CreditEntry> Entries)
{
    public string TitleText => Tr.T(Title);
}

/// <summary>Who made the software and the sounds in the game. The list is in Data/General/credits.json.</summary>
public class CreditsViewModel
{
    private record CreditsFile(List<CreditGroup> Groups);

    public List<CreditGroup> Groups { get; } = Load();

    private static List<CreditGroup> Load()
    {
        string path = Path.Combine(PathService.DataRoot, "General", "credits.json");
        try
        {
            return JsonSerializer.Deserialize<CreditsFile>(File.ReadAllText(path), JsonSerializerOptions.Web)?.Groups ?? [];
        }
        catch (System.Exception e) when (e is IOException or JsonException)
        {
            // The page stays empty, the game does not need it
            return [];
        }
    }
}
