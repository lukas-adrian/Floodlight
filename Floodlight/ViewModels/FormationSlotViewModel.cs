using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;
using System;
using System.Numerics;

namespace Floodlight.ViewModels;

public partial class FormationSlotViewModel : ViewModelBase
{
    private readonly FormationSlot _model;
    private Vector2 _position;
    private TacticalZone _zone;

    public Action? OnPositionChanged { get; set; }

    public Vector2 Position 
    { 
        get => _position;
        set 
        {
            if (SetProperty(ref _position, value))
            {
                _model.Position = value;
                OnPositionChanged?.Invoke();
            }
        }
    }

    public TacticalZone Zone
    {
        get => _zone;
        set 
        {
            if (SetProperty(ref _zone, value))
            {
                _model.Zone = value;
                OnPropertyChanged(nameof(CurrentStrength));
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentStrength))]
    private Player? _assignedPlayer;

    public double CurrentStrength
    {
        get
        {
            if (AssignedPlayer == null) return 0;
            // --- FIX: Use CalculateMatchRating ---
            var assignedPosition = TacticalZoneMapper.ToPosition(Zone);
            return AssignedPlayer.CalculateMatchRating(assignedPosition);
        }
    }

    public FormationSlotViewModel(FormationSlot model)
    {
        _model = model;
        _position = model.Position;
        _zone = model.Zone;
        _assignedPlayer = model.AssignedPlayer; 
    }

    public void UpdateFromTemplate(FormationSlot template)
    {
        Position = template.Position;
        Zone = template.Zone;
    }
}
