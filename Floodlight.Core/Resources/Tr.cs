using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Floodlight.Core.Models;
using Floodlight.Core.Services;

namespace Floodlight.Core.Resources;

/// <summary>
/// Translates the texts that are not in Strings.resx. The English text is the key, the translations are in
/// Data/Languages/[language].json. A text without translation stays English.
/// </summary>
public static class Tr
{
    private static readonly ConcurrentDictionary<string, Dictionary<string, string>> Languages = new();

    private static CultureInfo Culture => Strings.Culture ?? CultureInfo.CurrentUICulture;

    /// <summary>Fixed text.</summary>
    public static string T(string text) =>
        Languages.GetOrAdd(Culture.TwoLetterISOLanguageName, Load).GetValueOrDefault(text, text);

    /// <summary>Text with values. The key has numbers in place of the values: "{0} years".</summary>
    public static string F(FormattableString text)
    {
        try
        {
            return string.Format(Culture, T(text.Format), text.GetArguments());
        }
        catch (FormatException)
        {
            // Broken placeholder in the language file
            return text.ToString(Culture);
        }
    }

    /// <summary>Short name of a position, "IV" in German.</summary>
    public static string Short(Position position) =>
        Strings.ResourceManager.GetString($"Position_{position}_Short", Strings.Culture) ?? position.ToString();

    /// <summary>Name of an enum value from Strings.resx, otherwise NervesOfSteel becomes "Nerves of steel".</summary>
    public static string Name(Enum value, string suffix = "")
    {
        string type = value.GetType().Name, name = value.ToString();
        // The keys are Talent_High, Tactics_PlayStyle_Normal and Skill_Heading
        foreach (string prefix in new[] { type, $"Tactics_{type}", type.Replace("Type", "") })
            if (Strings.ResourceManager.GetString($"{prefix}_{name}{suffix}", Strings.Culture) is { } text) return text;
        return T(string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? $" {char.ToLower(c)}" : c.ToString())));
    }

    private static Dictionary<string, string> Load(string language)
    {
        string path = Path.Combine(PathService.LanguagesFolderPath, $"{language}.json");
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new();
        }
        catch (JsonException ex)
        {
            Console.WriteLine($"Language file {path} is broken: {ex.Message}");
        }
        return new();
    }
}
