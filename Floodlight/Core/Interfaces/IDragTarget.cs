using Floodlight.ViewModels;
using System.Numerics;

namespace Floodlight.Core.Interfaces;

public interface IDragTarget
{
    /// <summary>
    /// Position of this target for coordinate-based detection
    /// </summary>
    Vector2 Position { get; }
    
    /// <summary>
    /// Screen bounds for intersection detection
    /// </summary>
    Avalonia.Rect ScreenBounds { get; }
    
    /// <summary>
    /// Whether this target can accept the dragged player
    /// </summary>
    bool CanAcceptPlayer(PlayerCardViewModel player);
    
    /// <summary>
    /// Accept a player into this target
    /// </summary>
    void AcceptPlayer(PlayerCardViewModel player);
    
    /// <summary>
    /// Remove the current player from this target
    /// </summary>
    void RemovePlayer();
    
    /// <summary>
    /// Get the current player in this target (null if empty)
    /// </summary>
    PlayerCardViewModel? CurrentPlayer { get; }
    
    /// <summary>
    /// Whether this target is currently occupied
    /// </summary>
    bool IsOccupied { get; }
    
    /// <summary>
    /// Type of target for debugging/logging
    /// </summary>
    string TargetType { get; }
}
