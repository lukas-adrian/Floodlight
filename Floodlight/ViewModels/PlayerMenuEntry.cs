using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Floodlight.ViewModels;

/// <summary>One line of a menu that is built when it opens. With children it opens a second menu.</summary>
public record PlayerMenuEntry(string Header, Action? Execute = null, List<PlayerMenuEntry>? Children = null, bool IsEnabled = true)
{
    /// <summary>Presents for a visit in hospital, or the reason why there is none.</summary>
    public static List<PlayerMenuEntry> ForVisit(HumorService humor, Player player, DateTime today, Action<CareResult> onDone)
    {
        if (humor.GetVisitObstacle(player, today) is { Length: > 0 } obstacle) return [new(obstacle, IsEnabled: false)];
        return Enum.GetValues<VisitGift>().Select(gift => new PlayerMenuEntry(gift switch
            {
                VisitGift.Flowers => Tr.T("With flowers"),
                VisitGift.Fruit   => Tr.T("With a fruit basket"),
                VisitGift.Beer    => Tr.T("With a crate of beer"),
                VisitGift.Console => Tr.T("With a games console"),
                _                 => Tr.T("Without a present")
            } + (HumorService.GetCost(gift) is > 0 and var cost ? $" ({FinanceViewModel.FormatMoney(cost)})" : ""), () =>
            {
                if (humor.Visit(player, today, gift) is { } result) onDone(result);
            })).ToList();
    }
}

/// <summary>Asks what the manager can do with this player right now. Empty for players of other clubs.</summary>
public class PlayerActionsRequest(Player player) : RequestMessage<List<PlayerMenuEntry>>
{
    public Player Player { get; } = player;
}

/// <summary>Captain or taker of a set piece, one column of the window.</summary>
public record RoleRow(string Title, string Name, string Tooltip, bool IsMissing, Func<List<PlayerMenuEntry>> GetEntries)
{
    public List<RoleChoice> Choices => GetEntries().Select(e => new RoleChoice(e.Header, new RelayCommand(e.Execute!), !e.IsEnabled)).ToList();
}

/// <summary>The one who does it at the moment cannot be clicked.</summary>
public record RoleChoice(string Text, ICommand Choose, bool IsChosen);
