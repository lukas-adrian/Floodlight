using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.Core.Services;

/// <summary>
/// Writes a completed matchday to the save database in a single batch.
/// Called once — either on manual save or autosave after the match ends.
/// Never called mid-match. No partial writes.
/// </summary>
public class MatchResultWriter
{
    private readonly GameDbContext _db;

    public MatchResultWriter(GameDbContext db)
    {
        _db = db;
    }

    // -----------------------------------------------------------------------
    // Public API
    // -----------------------------------------------------------------------

    /// <summary>
    /// Writes the player's live match and all side matches to the database.
    /// Also updates MatchRecord stats, PlayerMatchStat, and SeasonPlayerStat.
    /// </summary>
    public async Task WriteMatchDayAsync(
        LiveMatchState liveState,
        List<SideMatchState> sideMatches,
        int seasonId)
    {
        // --- Live match ---
        await WriteLiveMatchAsync(liveState, seasonId);

        // --- Side matches ---
        foreach (var side in sideMatches)
            await WriteSideMatchAsync(side, seasonId);

        await _db.SaveChangesAsync();
    }

    // -----------------------------------------------------------------------
    // Live match
    // -----------------------------------------------------------------------

    private async Task WriteLiveMatchAsync(LiveMatchState state, int seasonId)
    {
        var record = await _db.Set<MatchRecord>().FindAsync(state.MatchRecordId);
        if (record == null) return;

        // Scores and stats
        record.HomeGoals         = state.HomeGoals;
        record.AwayGoals         = state.AwayGoals;
        record.HomeShots         = state.HomeShots;
        record.AwayShots         = state.AwayShots;
        record.HomeShotsOnTarget = state.HomeShotsOnTarget;
        record.AwayShotsOnTarget = state.AwayShotsOnTarget;
        record.HomePossession    = state.HomePossession;
        record.AwayPossession    = state.AwayPossession;
        record.IsPlayed          = true;
        
        WriteMatchEvents(record.Id, state.Events);

        // Player stats — both squads
        await WriteSquadStatsAsync(state, state.Home, record, seasonId);
        await WriteSquadStatsAsync(state, state.Away, record, seasonId);
    }

    // -----------------------------------------------------------------------
    // Side matches
    // -----------------------------------------------------------------------

    private async Task WriteSideMatchAsync(SideMatchState side, int seasonId)
    {
        var record = await _db.Set<MatchRecord>().FindAsync(side.MatchRecordId);
        if (record == null) return;

        record.HomeGoals  = side.HomeGoals;
        record.AwayGoals  = side.AwayGoals;
        record.IsPlayed   = true;

        // Side matches have no PlayerMatchSlot data — skip player stats
        // SeasonPlayerStat for side match players is not updated here;
        // that requires full squad data which BatchSimEngine doesn't track.
    }

    // -----------------------------------------------------------------------
    // Squad stats writer
    // -----------------------------------------------------------------------

    private async Task WriteSquadStatsAsync(
        LiveMatchState state, SquadMatchState squad, MatchRecord record, int seasonId)
    {
        var allSlots = squad.PitchPlayers.Concat(squad.BenchPlayers);

        foreach (var slot in allSlots)
        {
            // Only write stats for players who actually played
            if (slot.MinutesPlayed == 0 && !slot.IsOnPitch) continue;

            int minutesPlayed = slot.IsOnPitch
                ? slot.MinutesPlayed
                : slot.SubstitutedAtMinute ?? slot.MinutesPlayed;

            // 0 = no note
            float matchRating = MatchNoteCalculator.HasNote(slot) ? (float)MatchNoteCalculator.Calculate(state, squad, slot) : 0;

            // --- PlayerMatchStat ---
            var matchStat = new PlayerMatchStat
            {
                MatchRecordId      = record.Id,
                PlayerId           = slot.Player.Id,
                TeamId             = squad.Team.Id,
                Goals              = slot.Goals,
                Assists            = slot.Assists,
                YellowCards        = slot.YellowCards,
                RedCard            = slot.RedCard,
                MatchRating        = matchRating,
                MinutesPlayed      = minutesPlayed,
                WasSubstituted     = slot.WasSubstituted,
                SubstitutedAtMinute = slot.SubstitutedAtMinute,
                PositionPlayed     = slot.AssignedPosition
            };
            _db.Set<PlayerMatchStat>().Add(matchStat);

            // --- SeasonPlayerStat ---
            await UpsertSeasonStatAsync(slot, squad.Team.Id, seasonId, minutesPlayed, matchRating);
        }
    }

    // -----------------------------------------------------------------------
    // Season stat upsert
    // -----------------------------------------------------------------------

    private async Task UpsertSeasonStatAsync(
        PlayerMatchSlot slot, int teamId, int seasonId,
        int minutesPlayed, float matchRating)
    {
        var season = await _db.Set<SeasonPlayerStat>()
            .FirstOrDefaultAsync(s =>
                s.SeasonId == seasonId &&
                s.PlayerId == slot.Player.Id &&
                s.TeamId   == teamId);

        if (season == null)
        {
            season = new SeasonPlayerStat
            {
                SeasonId = seasonId,
                PlayerId = slot.Player.Id,
                TeamId   = teamId
            };
            _db.Set<SeasonPlayerStat>().Add(season);
        }

        season.MatchesPlayed++;
        season.MinutesPlayed  += minutesPlayed;
        season.Goals          += slot.Goals;
        season.Assists        += slot.Assists;
        season.YellowCards    += slot.YellowCards;
        if (slot.RedCard) season.RedCards++;
        season.MatchRatingSum += matchRating;
        if (matchRating > 0) season.MatchRatingCount++;
    }

    private void WriteMatchEvents(int matchRecordId, List<MatchEvent> events)
    {
        var relevant = events.Where(e =>
            e.Type is MatchEventType.Goal
                or MatchEventType.YellowCard
                or MatchEventType.RedCard
                or MatchEventType.YellowRedCard
                or MatchEventType.Substitution);

        foreach (var ev in relevant)
        {
            _db.MatchEventRecords.Add(new MatchEventRecord
            {
                MatchRecordId     = matchRecordId,
                Minute            = ev.Minute,
                Type              = ev.Type,
                IsHomeTeam        = ev.IsHomeTeam,
                MainPlayerId      = ev.MainPlayer?.Id,
                SecondaryPlayerId = ev.Type == MatchEventType.Substitution
                    ? ev.PlayerIn?.Id
                    : ev.SecondaryPlayer?.Id
            });
        }
    }
}