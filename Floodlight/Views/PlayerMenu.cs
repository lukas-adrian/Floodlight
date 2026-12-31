using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.ViewModels;

namespace Floodlight.Views;

/// <summary>
/// Context menu of a player: views:PlayerMenu.Player="{Binding Player}". On the list around it
/// views:PlayerMenu.List says which players the arrows of the details go through, otherwise the visible rows.
/// Only a club: views:PlayerMenu.Club="{Binding Team}".
/// </summary>
public class PlayerMenu : AvaloniaObject
{
    public static readonly AttachedProperty<Player?> PlayerProperty =
        AvaloniaProperty.RegisterAttached<PlayerMenu, Control, Player?>("Player");
    public static readonly AttachedProperty<IEnumerable<Player>?> ListProperty =
        AvaloniaProperty.RegisterAttached<PlayerMenu, Control, IEnumerable<Player>?>("List");
    public static readonly AttachedProperty<Team?> ClubProperty =
        AvaloniaProperty.RegisterAttached<PlayerMenu, Control, Team?>("Club");

    static PlayerMenu()
    {
        PlayerProperty.Changed.AddClassHandler<Control>((control, e) =>
            control.ContextMenu = e.NewValue is Player player ? Create(control, player) : null);
        ClubProperty.Changed.AddClassHandler<Control>((control, e) =>
            control.ContextMenu = e.NewValue is Team club ? new ContextMenu { Classes = { MenuClass }, ItemsSource = new[] { CreateClubItem(club.Id) } } : null);
    }

    public static Player? GetPlayer(Control control) => control.GetValue(PlayerProperty);
    public static void SetPlayer(Control control, Player? player) => control.SetValue(PlayerProperty, player);
    public static IEnumerable<Player>? GetList(Control control) => control.GetValue(ListProperty);
    public static void SetList(Control control, IEnumerable<Player>? list) => control.SetValue(ListProperty, list);
    public static Team? GetClub(Control control) => control.GetValue(ClubProperty);
    public static void SetClub(Control control, Team? club) => control.SetValue(ClubProperty, club);

    // The style needs it, otherwise the rules of the list reach the menu
    private const string MenuClass = "RowMenu";

    private static ContextMenu Create(Control control, Player player)
    {
        var watch = new MenuItem { Command = new RelayCommand(() => WeakReferenceMessenger.Default.Send(new WatchPlayerMessage(player))) };
        var items = new[]
            {
                new MenuItem
                {
                    Header = Tr.T("Player information"),
                    Command = new RelayCommand(() => WeakReferenceMessenger.Default.Send(new ShowPlayerDetailMessage(player, FindList(control))))
                },
                new MenuItem
                {
                    Header = Tr.T("Make an appointment"),
                    Command = new RelayCommand(() => WeakReferenceMessenger.Default.Send(new PlanAppointmentMessage(player)))
                },
                watch,
                CreateClubItem(player.TeamId)
            };
        var menu = new ContextMenu { Classes = { MenuClass }, ItemsSource = items };
        // The club and the watchlist can change while the row is visible
        menu.Opening += (_, _) =>
        {
            var request = WeakReferenceMessenger.Default.Send(new IsWatchedRequest(player));
            bool? isWatched = request.HasReceivedResponse ? request.Response : null;
            watch.IsVisible = isWatched != null;
            watch.Header = isWatched == true ? Tr.T("Forget") : Tr.T("Remember");

            var actions = WeakReferenceMessenger.Default.Send(new PlayerActionsRequest(player));
            menu.ItemsSource = actions is { HasReceivedResponse: true, Response.Count: > 0 }
                ? items.Cast<Control>().Append(new Separator()).Concat(actions.Response.Select(CreateItem)).ToList() : items;
        };
        return menu;
    }

    private static MenuItem CreateItem(PlayerMenuEntry entry) => new()
    {
        Header = entry.Header,
        IsEnabled = entry.IsEnabled,
        Command = entry.Execute == null ? null : new RelayCommand(entry.Execute),
        ItemsSource = entry.Children?.Select(CreateItem).ToList()
    };

    /// <summary>Opens the entries as a menu above or below the control. A click on passThrough works although the menu is open.</summary>
    public static void Show(Control control, List<PlayerMenuEntry> entries, Control? passThrough = null) =>
        new MenuFlyout { ItemsSource = entries.Select(CreateItem).ToList(), OverlayInputPassThroughElement = passThrough }.ShowAt(control);

    private static MenuItem CreateClubItem(int? teamId) => new()
    {
        Header = Tr.T("Club information"),
        IsVisible = teamId != null,
        Command = new RelayCommand(() => WeakReferenceMessenger.Default.Send(new ShowClubMessage(teamId!.Value)))
    };

    /// <summary>The players around the clicked one, null if he stands alone.</summary>
    private static List<Player>? FindList(Control control)
    {
        if (control.FindAncestorOfType<ItemsControl>() is not { } list) return null;
        if (GetList(list) is { } players) return players.ToList();
        return list.GetRealizedContainers().OrderBy(list.IndexFromContainer)
            .Select(c => c.GetVisualDescendants().Prepend(c).OfType<Control>().Select(GetPlayer).FirstOrDefault(p => p != null))
            .OfType<Player>().ToList();
    }
}
