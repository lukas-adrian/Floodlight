using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.ViewModels;

/// <summary>Words for derbies, rivals and friends.</summary>
public static class ClubTieText
{
    public static string Get(TieKind kind) => kind switch
    {
        TieKind.Derby   => Tr.T("Derby"),
        TieKind.Rival   => Tr.T("Rival"),
        TieKind.Special => Tr.T("Big match"),
        _               => Tr.T("Friend")
    };

    public static string GetPlural(TieKind kind) => kind switch
    {
        TieKind.Derby   => Tr.T("Derbies"),
        TieKind.Rival   => Tr.T("Rivals"),
        TieKind.Special => Tr.T("Big matches"),
        _               => Tr.T("Friends")
    };

    /// <summary>What the match is called, null if it is nothing special.</summary>
    public static string? GetMatch(ClubTie? tie) => tie == null ? null
        : tie.Name != "" ? tie.Name
        : tie.Kind switch
        {
            TieKind.Derby   => Tr.T("Derby"),
            TieKind.Rival   => Tr.T("against the rival"),
            TieKind.Special => Tr.T("Big match"),
            _               => Tr.T("among friends")
        };
}
