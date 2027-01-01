using CommunityToolkit.Mvvm.ComponentModel;
using Floodlight.Core.Models;
using Floodlight.Core.Resources; // This using is no longer needed for PositionDisplay
using System.Numerics;
using Avalonia;
using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using Floodlight.Core.Services;
using Floodlight.Services;

namespace Floodlight.ViewModels;

/// <summary>Live values of a player, shown on the card while a match is paused.</summary>
public record PlayerMatchInfo(double Note, double Fatigue, double FitnessFactor, bool HasNote, string Status);

public partial class PlayerCardViewModel : ViewModelBase
{
    // Only set in the match pause, the card then also shows note and energy
    public Func<Player, PlayerMatchInfo?>? MatchInfoLookup { get; init; }

    private PlayerMatchInfo? MatchInfo => Player == null ? null : MatchInfoLookup?.Invoke(Player);

    public bool HasMatchInfo => MatchInfo != null;
    public double FitnessFactor => MatchInfo?.FitnessFactor ?? 1.0;
    public string NoteText => MatchInfo is { HasNote: true } info ? MatchNoteText.Get(info.Note) : "-";
    public string NoteColor => MatchInfo switch
    {
        { HasNote: true, Note: >= 6.5 } => "#1E8449",
        { HasNote: true, Note: < 5.5 } => "#C0392B",
        _ => "#2C3E50"
    };
    public double EnergyWidth => (1.0 - (MatchInfo?.Fatigue ?? 0.0)) * (PitchConstants.CardWidth - 12);
    public string EnergyColor => (MatchInfo?.Fatigue ?? 0.0) switch
    {
        > 0.75 => "#E74C3C",
        > 0.5 => "#F39C12",
        _ => "#2ECC71"
    };

    // Of the next match, only bans in it are shown. Set by FormationViewModel
    public Competition Competition { get; set; } = Competition.League;

    /// <summary>Short text for injured, banned and booked players.</summary>
    public string StatusText
    {
        get
        {
            if (Player == null) return string.Empty;
            if (MatchInfo is { } info) return info.Status;
            if (Player.InjuryDaysRemaining > 0) return Tr.F($"INJ {Player.InjuryDaysRemaining}");
            int banned = PlayerAvailability.GetBanned(Player, Competition);
            return banned > 0 ? Tr.F($"BAN {banned}") : string.Empty;
        }
    }
    public bool HasStatus => StatusText != "";
    public bool IsInjured => Player != null && (MatchInfo is { } info ? info.Status == Tr.T("INJ") : Player.InjuryDaysRemaining > 0);
    // Yellow card yellow, everything that keeps a player away red
    public string StatusColor => MatchInfo?.Status == Tr.T("YEL") ? "#B7950B" : "#C0392B";
    public string? StatusTooltip => Player != null && PlayerAvailability.GetText(Player, Competition) is { Length: > 0 } text ? text : null;

    public string FormText => Player?.Form.ToString("0") ?? "";
    public string MotivationText => Player?.Motivation.ToString("0") ?? "";

    // From this share of his strength on a player can do the job on a foreign position
    private const double KnownPosition = 0.75;

    private Position ZonePosition => TacticalZoneMapper.ToPosition(Zone);

    /// <summary>Position of the player, on the pitch also the place he plays on: ST→CM.</summary>
    public string PositionText => Player == null ? "" : !IsOnPitch || Player.Position == ZonePosition
        ? Tr.Short(Player.Position) : $"{Tr.Short(Player.Position)}→{Tr.Short(ZonePosition)}";

    public bool IsOwnPosition => IsOnPitch && Player != null && Player.Position == ZonePosition;
    public bool IsKnownPosition => IsOnPitch && Player != null && !IsOwnPosition && GetFit(ZonePosition) >= KnownPosition;
    public bool IsWrongPosition => IsOnPitch && Player != null && GetFit(ZonePosition) < KnownPosition;
    public string FitColor => GetFitColor(ZonePosition);
    public string GhostFitColor => GetFitColor(TacticalZoneMapper.ToPosition(GhostZone));

    public string? FitTooltip => !IsOnPitch || Player == null ? null
        : IsOwnPosition ? Tr.F($"His own position, strength today {Player.CalculateMatchRating(ZonePosition):0.0}")
        : Tr.F($"Strength today as {Tr.Short(Player.Position)}: {Player.CalculateMatchRating(Player.Position):0.0}, here as {Tr.Short(ZonePosition)}: {Player.CalculateMatchRating(ZonePosition):0.0}");

    /// <summary>Strength today, on the pitch at the place he plays on.</summary>
    public string RatingText => IsOnPitch ? PitchMatchRatingText : Player?.MatchRating.ToString("0.0") ?? "";

    // Below that it costs a lot of strength, for example after an injury
    private const double Weak = 50;
    public bool IsUnfit => Player != null && (Player.Condition < Weak || Player.Freshness < Weak);

    // Only one fits into the column, the tooltip shows all
    public string SideText
    {
        get
        {
            if (Player == null) return "";
            var known = SidePositions.Get(Player).Select(Tr.Short).ToList();
            return known.Count > 1 ? $"{known[0]} +{known.Count - 1}" : string.Concat(known);
        }
    }
    public string? SideTooltip => Player != null && GetSideText(Player) is { Length: > 0 } text ? text : null;

    /// <summary>All other positions, also the ones he is still learning.</summary>
    public static string GetSideText(Player player) => string.Join(", ", SidePositions.Get(player).Select(Tr.Short)
        .Concat(player.PositionProgress.Where(p => p.Value is >= 1 and < 100).Select(p => $"{Tr.Short(p.Key)} {p.Value:0} %")));

    /// <summary>Matches on other positions on the way to a new main position, empty if there are none.</summary>
    public static string GetChangeText(Player player, DateTime date) => string.Join(", ", player.PositionMatches.Where(p => p.Value >= 1).OrderByDescending(p => p.Value)
        .Select(p => Tr.F($"{Tr.Short(p.Key)} {Math.Floor(p.Value):0} of {PositionChange.GetNeeded(player, date)} matches")));

    public string RatingTooltip => Player == null ? "" : Tr.F($"Condition {Player.Condition:0}, freshness {Player.Freshness:0}, form {Player.Form:0}, motivation {Player.Motivation:0}");

    public string EmptyText => IsOnPitch ? $"{Tr.Short(ZonePosition)}: {Tr.T("empty")}" : Tr.T("(Empty Bench Slot)");

    // The mouse is over the row of this player in the list
    [ObservableProperty] private bool _isHighlighted;

    private double GetFit(Position position) => Player == null ? 0 : Player.GetPositionFit(position);

    private string GetFitColor(Position position) => Player == null || GetFit(position) < KnownPosition ? "#C0392B"
        : Player.Position == position ? "#1E8449" : "#9A6700";

    private void RefreshFit()
    {
        OnPropertyChanged(nameof(PositionText));
        OnPropertyChanged(nameof(IsOwnPosition));
        OnPropertyChanged(nameof(IsKnownPosition));
        OnPropertyChanged(nameof(IsWrongPosition));
        OnPropertyChanged(nameof(FitColor));
        OnPropertyChanged(nameof(FitTooltip));
        OnPropertyChanged(nameof(RatingText));
        OnPropertyChanged(nameof(IsUnfit));
        OnPropertyChanged(nameof(RatingTooltip));
        OnPropertyChanged(nameof(SideText));
        OnPropertyChanged(nameof(SideTooltip));
        OnPropertyChanged(nameof(EmptyText));
    }

    partial void OnGhostZoneChanged(TacticalZone value) => OnPropertyChanged(nameof(GhostFitColor));

    // Set by FormationViewModel
    [ObservableProperty] private bool _isCaptain;

    public void RefreshStatus()
    {
        OnPropertyChanged(nameof(FormText));
        OnPropertyChanged(nameof(MotivationText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(IsInjured));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(StatusTooltip));
        RefreshFit();
    }

    /// <summary>Shows the current match values, called whenever the match is paused.</summary>
    public void RefreshMatchInfo()
    {
        RefreshStatus();
        OnPropertyChanged(nameof(HasMatchInfo));
        OnPropertyChanged(nameof(NoteText));
        OnPropertyChanged(nameof(NoteColor));
        OnPropertyChanged(nameof(EnergyWidth));
        OnPropertyChanged(nameof(EnergyColor));
        OnPropertyChanged(nameof(PitchMatchRatingText));
    }

    /// <summary>
    /// The assigned position is stored on the player and may have been changed by a match.
    /// </summary>
    public void SyncAssignedPosition()
    {
        if (Player == null) return;
        Player.AssignedPosition = MapZoneToPosition(Zone);
        OnPropertyChanged(nameof(PitchMatchRatingText));
        RefreshFit();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    // --- FIX: Remove NotifyPropertyChangedFor PositionDisplay/Tooltip ---
    private Player? _player;
    
    public FormationSlot? Slot { get; }

    [ObservableProperty]
    private Vector2 _position;

    [ObservableProperty]
    private TacticalZone _zone;
    
    [ObservableProperty]
    private DropZone _location = DropZone.Pitch;

    public bool IsEmpty => Player == null;
    public bool IsOnPitch => Location == DropZone.Pitch;

    public bool HasPlayer => Player != null;

    public string ShortNameDisplay => Player?.ShortName ?? string.Empty;

    public string PitchMatchRatingText => Player == null ? string.Empty : (Player.PitchMatchRating * FitnessFactor).ToString("0.0");

    public IEnumerable<SpecialSkill> ActiveSkillsDisplay => Player?.ActiveSkills ?? Enumerable.Empty<SpecialSkill>();
    
    public Avalonia.Media.Imaging.Bitmap? CardBackgroundImage => StyleService.GetBitmap(StyleService.CardBackgroundPath);
    
    public string Name => Player?.ShortName ?? Tr.T("Empty");
    
    public string PositionX => $"{Position.X:F0}";
    public string PositionY => $"{Position.Y:F0}";
    
        
    [ObservableProperty]
    private double _ghostStrength;
    [ObservableProperty]
    public TacticalZone _ghostZone;

    partial void OnGhostDropZoneChanged(DropZone value)
    {
        OnPropertyChanged(nameof(ShowZone));
        OnPropertyChanged(nameof(ShowGhostInfo));
        OnPropertyChanged(nameof(ShowInfoStrength));
    }

    [ObservableProperty]
    public DropZone _ghostDropZone;
    public bool ShowZone => HasPlayer && GhostDropZone == DropZone.Pitch && !IsDragging;
    public bool ShowGhostInfo => GhostDropZone == DropZone.Pitch && IsDragging;
    public bool ShowInfoStrength => !IsDragging || (GhostDropZone != DropZone.Pitch && IsDragging);
    partial void OnIsDraggingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowZone));
        OnPropertyChanged(nameof(ShowGhostInfo));
        OnPropertyChanged(nameof(ShowInfoStrength));
    }
    
    [ObservableProperty]
    private bool _isDragging;

    [ObservableProperty]
    private Rect _screenBounds;

    // --- FIX: Remove PositionDisplay and PositionTooltip properties ---
    // public string PositionDisplay => GetPositionString("Short");
    // public string PositionTooltip => GetPositionString("Long");

    public PlayerCardViewModel(Player? player = null, FormationSlot? slot = null)
    {
        _player = player;
        Slot = slot;
        
        if (slot != null)
        {
            _position = slot.Position;
            _zone = slot.Zone;
        }
        
        if (Player != null)
        {
            Player.AssignedPosition = MapZoneToPosition(Zone);
        }
    }
    
    public void Refresh()
    {
        // --- FIX: Remove calls to OnPropertyChanged for PositionDisplay/Tooltip ---
        // OnPropertyChanged(nameof(PositionDisplay));
        // OnPropertyChanged(nameof(PositionTooltip));
        // We need to notify that the Zone property has changed so the converter is re-evaluated
        OnPropertyChanged(nameof(Zone));
    }
    
    partial void OnPlayerChanged(Player? value)
    {
        if (value != null)
        {
            value.AssignedPosition = MapZoneToPosition(this.Zone);
        }

        OnPropertyChanged(nameof(HasPlayer));
        OnPropertyChanged(nameof(ShowZone));
        OnPropertyChanged(nameof(ShortNameDisplay));
        RefreshMatchInfo();
        OnPropertyChanged(nameof(ActiveSkillsDisplay));
    }
    
    partial void OnZoneChanged(TacticalZone value)
    {
        if (Player != null)
        {
            Player.AssignedPosition = MapZoneToPosition(value);
            OnPropertyChanged(nameof(PitchMatchRatingText));
            OnPropertyChanged(nameof(ActiveSkillsDisplay));
        }
        RefreshFit();
        // When Zone changes, we need to refresh the display
        OnPropertyChanged(nameof(Zone));
    }
    
    // --- FIX: Remove GetPositionString method ---
    // private string GetPositionString(string format)
    // {
    //     if (Player == null) return string.Empty;
    //     
    //     string keyPrefix = $"Position_{Player.Position.ToString()}";
    //     string resourceKey = $"{keyPrefix}_{format}";
    //     
    //     string? translatedString = Strings.ResourceManager.GetString(resourceKey, Strings.Culture);
    //     return translatedString ?? Player.Position.ToString();
    // }

    private Position MapZoneToPosition(TacticalZone zone)
    {
        if (Location != DropZone.Pitch)
        {
            return Player?.Position ?? Core.Models.Position.CM;
        }

        return TacticalZoneMapper.ToPosition(zone);
    }

    public static readonly HashSet<TacticalZone> DefenderZones = new()
    {
        TacticalZone.Sweeper, TacticalZone.LeftFullback, 
        TacticalZone.LeftCenterBack, TacticalZone.CenterBack,
        TacticalZone.RightCenterBack, TacticalZone.RightFullback
    };

    public static readonly HashSet<TacticalZone> DefensiveMidfielderZones = new()
    {
        TacticalZone.DefensiveMidfielder
    };

    public static readonly HashSet<TacticalZone> CentralMidfielderZones = new()
    {
        TacticalZone.LeftMidfielder, TacticalZone.CentralMidfielder, TacticalZone.RightMidfielder
    };

    public static readonly HashSet<TacticalZone> AttackingMidfielderZones = new()
    {
        TacticalZone.AttackingMidfielder
    };

    public static readonly HashSet<TacticalZone> AttackerZones = new()
    {
        TacticalZone.LeftWinger, TacticalZone.RightWinger, TacticalZone.Striker
    };

    public bool IsDefender() => DefenderZones.Contains(Zone);
    public bool IsDefensiveMidfielder() => DefensiveMidfielderZones.Contains(Zone);
    public bool IsAttackingMidfielder() => AttackingMidfielderZones.Contains(Zone);
    public bool IsAttacker() => AttackerZones.Contains(Zone);
}
