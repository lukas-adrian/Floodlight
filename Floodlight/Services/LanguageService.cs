using System.Globalization;
using Floodlight.Core.Resources;

namespace Floodlight.Services;

/// <summary>Sets the language of the game. Numbers and dates follow it and not the one of Windows.</summary>
public static class LanguageService
{
    /// <summary>Language of the computer, English if the game does not speak it. Set never changes it.</summary>
    public static string GetSystemLanguage() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en";

    public static void Set(string language)
    {
        var culture = new CultureInfo(language);
        Strings.Culture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
    }
}
