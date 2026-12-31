using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;
using System.Numerics;

namespace Floodlight.ViewModels;

public partial class PlayerSlotViewModel : ViewModelBase
{
    [ObservableProperty]
    private PlayerCardViewModel? _player;
    
    [ObservableProperty]
    private Vector2 _position;
    
    [ObservableProperty]
    private bool _isOccupied;

    public string SlotType { get; set; } = string.Empty; // "Bench" or "Reserve"
    public int SlotNumber { get; set; }

    public PlayerSlotViewModel(string slotType, int slotNumber, Vector2 position)
    {
        SlotType = slotType;
        SlotNumber = slotNumber;
        Position = position;
        IsOccupied = false;
    }

    public void AssignPlayer(PlayerCardViewModel player)
    {
        Player = player;
        IsOccupied = true;
        player.Position = Position;
    }

    public void RemovePlayer()
    {
        if (Player != null)
        {
            Player = null;
            IsOccupied = false;
        }
    }
}
