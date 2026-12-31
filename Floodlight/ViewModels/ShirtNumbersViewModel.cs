using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>One number of the shirt numbers, Player is null if it is free.</summary>
public record ShirtNumberTile(int Number, Player? Player, bool IsChosen)
{
    public string Name => Player?.ShortName ?? "";
    public bool IsTaken => Player != null;
}

/// <summary>Window with all shirt numbers: choose a player, then his new number. Two players can swap.</summary>
public partial class ShirtNumbersViewModel : ViewModelBase
{
    // Not after every change, otherwise it wears off
    private const double ReactionChance = 0.35;

    private readonly Team _team;
    private readonly Func<IEnumerable<(Player Player, Position Position)>> _getEleven;
    // The squad and the lineup show the numbers too
    private readonly Action _changed;
    private readonly Dictionary<Player, int> _before;
    private Player? _player;

    [ObservableProperty] private List<ShirtNumberTile> _tiles = [];
    [ObservableProperty] private string _hint = string.Empty;
    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _canUndo;

    public ShirtNumbersViewModel(Team team, Player? player, Func<IEnumerable<(Player Player, Position Position)>> getEleven, Action changed)
    {
        _team = team;
        _player = player;
        _getEleven = getEleven;
        _changed = changed;
        _before = team.Players.ToDictionary(p => p, p => p.ClubJerseyNumber);
        Refresh();
    }

    private void Refresh()
    {
        var wearers = _team.Players.GroupBy(p => p.ClubJerseyNumber).ToDictionary(g => g.Key, g => g.First());
        Tiles = Enumerable.Range(1, ShirtNumbers.Highest).Select(n => wearers.GetValueOrDefault(n) is var wearer
            ? new ShirtNumberTile(n, wearer, wearer != null && wearer == _player) : null!).ToList();
        Hint = _player == null ? Tr.T("Click on a player, then on his new number.")
            : Tr.F($"Which number for {_player.ShortName}? He has the {_player.ClubJerseyNumber}. If somebody wears the new one, the two swap.");
        CanUndo = _before.Any(b => b.Key.ClubJerseyNumber != b.Value);
    }

    [RelayCommand]
    private void Choose(ShirtNumberTile? tile)
    {
        if (tile == null) return;
        if (_player == null)
        {
            if (tile.Player == null) return;
            _player = tile.Player;
            Message = string.Empty;
        }
        else
        {
            var player = _player;
            _player = null;
            // A second click on the same player only ends the choice
            if (tile.Player != player)
            {
                var other = ShirtNumbers.Change(_team, player, tile.Number);
                Message = other == null ? Tr.F($"{player.ShortName} now wears the {tile.Number}.")
                    : Tr.F($"{player.ShortName} now wears the {tile.Number}, {other.ShortName} the {other.ClubJerseyNumber}.") + GetReaction(player, other, tile.Number);
                _changed();
            }
        }
        Refresh();
    }

    /// <summary>What the one says who had to give his number away. Without any effect.</summary>
    private static string GetReaction(Player player, Player other, int number)
    {
        if (Random.Shared.NextDouble() >= ReactionChance) return "";
        var texts = new List<string>
        {
            Tr.F($"{other.ShortName} had the {number} tattooed last week."),
            Tr.F($"{other.ShortName} says that he does not mind at all. He says it four times."),
            Tr.F($"The parents of {other.ShortName} ask who pays for the new shirts."),
            Tr.F($"{other.ShortName} is glad. Now he finally knows whose fault everything was."),
            Tr.F($"{player.ShortName} has already been seen in front of the mirror, with his back to it.")
        };
        if (number == 10)
        {
            texts.Add(Tr.F($"{player.ShortName} takes the corners in training on his own authority since then."));
            texts.Add(Tr.F($"{other.ShortName} asks if the number is worn out now."));
        }
        return " " + texts[Random.Shared.Next(texts.Count)];
    }

    [RelayCommand]
    private void Distribute()
    {
        _player = null;
        ShirtNumbers.Distribute(_team, _getEleven());
        Message = Tr.T("The first eleven wears 1 to 11, the others keep their number if it is free.");
        _changed();
        Refresh();
    }

    /// <summary>Back to the numbers from before the window was opened.</summary>
    [RelayCommand]
    private void Undo()
    {
        _player = null;
        foreach (var (player, number) in _before) player.ClubJerseyNumber = number;
        Message = string.Empty;
        _changed();
        Refresh();
    }

    [RelayCommand]
    private void Close() => WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
}
