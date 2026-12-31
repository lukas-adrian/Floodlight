using Avalonia;
using Floodlight.Core.Interfaces;
using Floodlight.ViewModels;
using System.Numerics;

namespace Floodlight.ViewModels.DragTargets;

public class ReserveSlotTarget : IDragTarget
{
    private PlayerCardViewModel? _player;
    private readonly int _slotNumber;

    public ReserveSlotTarget(int slotNumber, Vector2 position)
    {
        _slotNumber = slotNumber;
        Position = position;
    }

    public Vector2 Position { get; }
    
    public Avalonia.Rect ScreenBounds => _player?.ScreenBounds ?? new Avalonia.Rect();
    
    public string TargetType => $"Reserve{_slotNumber}";

    public bool CanAcceptPlayer(PlayerCardViewModel player) => true;

    public void AcceptPlayer(PlayerCardViewModel player)
    {
        _player = player;
        // Don't set position here - let the swap logic handle position assignment
        // player.Position = Position; // REMOVED - this was breaking exchanges
    }

    public void RemovePlayer()
    {
        _player = null;
    }

    public void UpdatePlayer(PlayerCardViewModel player)
    {
        _player = player;
    }

    public PlayerCardViewModel? CurrentPlayer => _player;
    public bool IsOccupied => _player != null;
    
    public int SlotNumber => _slotNumber;
}
