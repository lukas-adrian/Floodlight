using Floodlight.Core.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Windows.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services;

namespace Floodlight.ViewModels;

/// <summary>
/// Lineup screen for the paused match. Moves are only planned here and can be undone,
/// Apply() hands them to the match when it is resumed. The saved formation is not touched.
/// </summary>
public class MatchFormationViewModel : FormationViewModel
{
    private readonly MatchDayOrchestrator _orchestrator;
    private readonly bool _isHome;
    // Called after every substitution
    private readonly Action _onChanged;
    // Players on the pitch when the match was paused
    private readonly HashSet<int> _startIds = new();
    private int _substitutionsLeft;

    public override string ReserveTitle => Tr.T("Substituted");

    public MatchFormationViewModel(
        MatchDayOrchestrator orchestrator, Team team, bool isHome, Action onChanged, ICommand resumeCommand)
        : base(team)
    {
        _orchestrator = orchestrator;
        _isHome = isHome;
        _onChanged = onChanged;
        MatchPanel = new MatchTeamViewModel(orchestrator, isHome, onChanged, resumeCommand);
        OnLineupChanged = ShowTeam;
    }

    private SquadMatchState Squad =>
        _isHome ? _orchestrator.GetLiveState().Home : _orchestrator.GetLiveState().Away;

    /// <summary>Reads the current match state, called whenever the match is paused.</summary>
    public void Refresh()
    {
        var squad = Squad;
        var onPitch = squad.PitchPlayers.Where(p => p.IsOnPitch).ToList();

        _startIds.Clear();
        foreach (var slot in onPitch)
            _startIds.Add(slot.Player.Id);

        while (PitchSlots.Count > onPitch.Count)
            PitchSlots.RemoveAt(PitchSlots.Count - 1);
        while (PitchSlots.Count < onPitch.Count)
            PitchSlots.Add(NewCard(DropZone.Pitch));

        for (int i = 0; i < onPitch.Count; i++)
        {
            var card = PitchSlots[i];
            card.Zone = onPitch[i].Zone;
            card.Position = onPitch[i].PitchPosition;
            card.Player = onPitch[i].Player;
        }

        // Only after all cards have their player: a reused card still changes its old one
        foreach (var card in PitchSlots)
        {
            card.SyncAssignedPosition();
            card.RefreshMatchInfo();
        }

        _substitutionsLeft = squad.GetSubstitutionsLeft(_orchestrator.GetLiveState());
        RebuildReservePlayers();
        AnalyzeFormation();
        CalculateTeamStrength();
        MatchPanel!.Refresh();
        ShowTeam();
    }

    // Also planned moves count
    private void ShowTeam() => MatchPanel?.ShowTeam(PitchSlots.Where(c => c.Player != null).Select(c => (c.Player!, c.Zone)).ToList());

    /// <summary>
    /// Hands the planned substitutions and positions to the match.
    /// Returns false if the match refused a substitution.
    /// </summary>
    public bool Apply()
    {
        var cards = PitchSlots.Where(c => c.Player != null).ToList();
        var leaving = Squad.PitchPlayers
            .Where(p => p.IsOnPitch && cards.All(c => c.Player!.Id != p.Player.Id))
            .ToList();

        foreach (var card in cards.Where(c => !_startIds.Contains(c.Player!.Id)))
        {
            // Preferably the player whose place is taken over
            var off = leaving.FirstOrDefault(p => p.Zone == card.Zone) ?? leaving.First();
            leaving.Remove(off);

            var (success, reason) = _orchestrator.MakeSubstitution(_isHome, off.Player, card.Player!);
            if (!success)
            {
                Refresh();
                MatchPanel!.Message = reason ?? Tr.T("Not possible.");
                return false;
            }
            _onChanged();
        }

        foreach (var card in cards)
            _orchestrator.ReassignPosition(_isHome, card.Player!,
                TacticalZoneMapper.ToPosition(card.Zone), card.Zone, card.Position);

        return true;
    }

    protected override bool CanDrop(Vector2? dropPosition)
    {
        string? refusal = GetRefusal(dropPosition);
        MatchPanel!.Message = refusal ?? string.Empty;
        return refusal == null;
    }

    private string? GetRefusal(Vector2? dropPosition)
    {
        if (DraggedItem?.Player == null) return Tr.T("Not possible.");
        if (DraggedItem.Location == DropZone.PlayerList)
        {
            if (!_startIds.Contains(DraggedItem.Player.Id))
                return Tr.F($"{DraggedItem.Player.ShortName} has already been substituted.");
            // Only planned so far: back onto the pitch undoes it
            if (DropTarget is not PlayerCardViewModel { Location: DropZone.Pitch })
                return Tr.T("Drag the player onto the pitch to undo the substitution.");
        }
        if (CurrentDropZone == DropZone.PlayerList)
            return Tr.T("Drag a player from the bench onto the pitch to substitute.");

        if (DropTarget is PlayerCardViewModel target)
        {
            if (target.Location == DraggedItem.Location) return null;
            if (target.Player == null) return Tr.T("Not possible.");

            var incoming = DraggedItem.Location == DropZone.Pitch ? target.Player : DraggedItem.Player;
            var outgoing = DraggedItem.Location == DropZone.Pitch ? DraggedItem.Player : target.Player;
            int planned = PitchSlots.Count(c => c.Player != null
                && c.Player != outgoing && !_startIds.Contains(c.Player.Id));
            if (!_startIds.Contains(incoming.Id)) planned++;
            if (planned <= _substitutionsLeft) return null;
            var squad = Squad;
            return _substitutionsLeft == 0 && squad.SubstitutionsUsed < squad.MaxSubstitutions
                ? Tr.F($"All {squad.MaxWindows} substitution windows are used, only the breaks are free.") : Tr.T("No substitutions left.");
        }

        // Exactly one goalkeeper: his place can only be swapped
        if (DraggedItem.Location == DropZone.Pitch && dropPosition.HasValue)
        {
            var zone = DetermineZone(dropPosition.Value);
            // After a red card for the goalkeeper somebody has to go into the empty goal
            bool isGoalEmpty = PitchSlots.All(c => c.Zone != TacticalZone.Goalkeeper);
            if ((zone == TacticalZone.Goalkeeper) != (DraggedItem.Zone == TacticalZone.Goalkeeper) && !isGoalEmpty)
                return Tr.T("The goalkeeper can only be swapped with another player.");
        }
        return null;
    }

    /// <summary>
    /// The list shows the substituted players instead of the unused squad, planned ones included.
    /// They cannot come back, so they must not appear on the bench.
    /// </summary>
    protected override void RebuildReservePlayers()
    {
        var onPitch = PitchSlots.Where(c => c.Player != null).Select(c => c.Player!.Id).ToHashSet();

        BenchSlots.Clear();
        foreach (var slot in Squad.BenchPlayers.Where(p => !onPitch.Contains(p.Player.Id)))
        {
            var card = NewCard(DropZone.BenchArea);
            card.Player = slot.Player;
            BenchSlots.Add(card);
        }

        ReservePlayers.Clear();
        foreach (var slot in Squad.PitchPlayers.Where(p => !onPitch.Contains(p.Player.Id)))
        {
            var card = NewCard(DropZone.PlayerList);
            card.Player = slot.Player;
            ReservePlayers.Add(card);
        }

        // Runs after every move, so the counter always includes the planned substitutions
        int planned = PitchSlots.Count(c => c.Player != null && !_startIds.Contains(c.Player.Id));
        MatchPanel!.ShowSubstitutions(_substitutionsLeft - planned, planned > 0);
    }

    // Changes during a match must not overwrite the saved formation
    protected override void SaveFormation()
    {
    }

    private PlayerCardViewModel NewCard(DropZone location) =>
        new() { Location = location, GhostDropZone = DropZone.Pitch, MatchInfoLookup = GetMatchInfo };

    private PlayerMatchInfo? GetMatchInfo(Player player)
    {
        var squad = Squad;
        var slot = squad.PitchPlayers.Concat(squad.BenchPlayers)
            .FirstOrDefault(p => p.Player.Id == player.Id);
        if (slot == null) return null;

        double note = MatchNoteCalculator.Calculate(_orchestrator.GetLiveState(), squad, slot);
        return new PlayerMatchInfo(note, slot.Fatigue, slot.FitnessFactor, MatchNoteCalculator.HasNote(slot),
            slot.RedCard ? Tr.T("RED") : slot.IsInjured ? Tr.T("INJ") : slot.YellowCards > 0 ? Tr.T("YEL") : string.Empty);
    }
}
