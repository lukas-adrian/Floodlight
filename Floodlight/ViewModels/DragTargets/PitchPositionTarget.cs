using Avalonia;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.ViewModels;
using System.Numerics;

namespace Floodlight.ViewModels.DragTargets;

public class PitchPositionTarget : IDragTarget
{
    private PlayerCardViewModel? _player;
    private readonly FormationSlot _formationSlot;

    public PitchPositionTarget(FormationSlot formationSlot)
    {
        _formationSlot = formationSlot;
        Position = formationSlot.Position;
    }

    public Vector2 Position { get; }
    
    public Avalonia.Rect ScreenBounds => _player?.ScreenBounds ?? new Avalonia.Rect();
    
    public string TargetType => "Pitch";

    public bool CanAcceptPlayer(PlayerCardViewModel player) => true;

    public void AcceptPlayer(PlayerCardViewModel player)
    {
        _player = player;
        player.Position = Position;
        player.Zone = _formationSlot.Zone;
        
        // Note: Slot property is read-only, so we can't assign it directly
        // The player will keep their original slot, but position and zone are updated
    }

    public void RemovePlayer()
    {
        if (_player != null)
        {
            // Note: Slot property is read-only, so we can't set it to null
            // The PlayerCardViewModel will keep its original slot reference
            _player = null;
        }
    }

    public void UpdatePlayer(PlayerCardViewModel player)
    {
        _player = player;
    }

    public PlayerCardViewModel? CurrentPlayer => _player;
    public bool IsOccupied => _player != null;
}
