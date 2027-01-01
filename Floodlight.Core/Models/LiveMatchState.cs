namespace Floodlight.Core.Models;

public class SquadMatchState
{
    public Team Team { get; set; } = null!;
    public List<PlayerMatchSlot> PitchPlayers { get; set; } = new();
    public List<PlayerMatchSlot> BenchPlayers { get; set; } = new();
    public TacticSettings Tactics { get; set; } = TacticSettings.CreateDefault();
    public TeamRoles? Roles { get; set; }
    public TeamDrill? Drill { get; set; }

    public int SubstitutionsUsed { get; set; } = 0;
    public int MaxSubstitutions { get; set; } = LeagueSubstitutions.UsualSubstitutions;

    // Stops in which the team has substituted. Several players in the same minute count once, the breaks do not count. Max 0 = no limit
    public int WindowsUsed { get; set; } = 0;
    public int MaxWindows { get; set; } = LeagueSubstitutions.UsualWindows;
    public int? LastWindowMinute { get; set; }

    /// <summary>Substitutions that are possible in this minute.</summary>
    public int GetSubstitutionsLeft(LiveMatchState state) =>
        MaxWindows == 0 || state.IsBreak || LastWindowMinute == state.CurrentMinute || WindowsUsed < MaxWindows ? Math.Max(0, MaxSubstitutions - SubstitutionsUsed) : 0;

    public int YellowCards { get; set; } = 0;
    public int RedCards { get; set; } = 0;

    // Half of the last team talk (0 = none yet), only one talk per half is allowed
    public int LastTeamTalkHalf { get; set; } = 0;

    public double Momentum { get; set; } = 1.0;
    public double MoraleMod { get; set; } = 1.0;
}

public class PlayerMatchSlot
{
    public Player Player { get; set; } = null!;
    public Position AssignedPosition { get; set; }
    public TacticalZone Zone { get; set; }

    public int MinutesPlayed { get; set; } = 0;
    // Minutes weighted with the effort of the tactics, costs freshness after the match
    public double Effort { get; set; }
    public double Fatigue { get; set; } = 0.0;    // 0.0 = fresh, 1.0 = exhausted

    // Tiredness costs strength from the 60th minute on, about 24 % after 90 minutes
    // An injured player can only limp until he is substituted
    public double FitnessFactor => (1.0 - Math.Max(0.0, Fatigue - 0.6) * 0.8) * (IsInjured ? 0.5 : 1.0) * TalkFactor;

    public bool IsInjured { get; set; } = false;

    // Effect of the manager's words to this player (1.0 = none), and the half of the last talk
    public double TalkFactor { get; set; } = 1.0;
    public int LastTalkHalf { get; set; } = 0;

    // Hidden form of the day (1.0 = normal), rolled once per match
    public double DayForm { get; set; } = 1.0;

    // Sum of good and bad actions so far, input for the match note
    public double ActionScore { get; set; } = 0.0;

    // Place on the pitch (0-1), only used for display
    public System.Numerics.Vector2 PitchPosition { get; set; }
    public double Morale { get; set; } = 1.0;     // 1.0 = normal, can go up or down
    public int Goals { get; set; } = 0;
    public int Assists { get; set; } = 0;
    public int YellowCards { get; set; } = 0;
    public bool RedCard { get; set; } = false;
    public bool IsOnPitch { get; set; } = true;
    // Not in the first eleven
    public bool CameOn { get; set; } = false;
    public bool WasSubstituted { get; set; } = false;
    public int? SubstitutedAtMinute { get; set; } = null;
}

public class LiveMatchState
{
    // Match identity
    public int MatchRecordId { get; set; }
    public int CurrentMinute { get; set; } = 0;
    public bool IsHalfTime { get; set; } = false;
    public bool IsFinished { get; set; } = false;

    // More than 1 on a bad pitch
    public double InjuryFactor { get; set; } = 1.0;

    public MatchReferee? Referee { get; set; }
    public List<RefereeMistake> Mistakes { get; } = new();

    // 120 as soon as a cup match goes into extra time
    public int EndMinute { get; set; } = 90;
    public bool IsExtraTime => EndMinute > 90;
    public bool IsExtraTimeBreak => IsExtraTime && CurrentMinute == 90;

    // Half time and the time before the extra time
    public bool IsBreak => CurrentMinute == 45 || IsExtraTimeBreak;

    // The half-time break already counts as second half, the break before the extra time as third
    public int CurrentHalf => CurrentMinute < 45 ? 1 : IsExtraTime ? 3 : 2;

    // Penalty shootout of a cup match, null without one
    public int? HomePenalties { get; set; }
    public int? AwayPenalties { get; set; }
    // In the order in which they were taken
    public List<Services.PenaltyShot> PenaltyShots { get; } = new();

    // Score
    public int HomeGoals { get; set; } = 0;
    public int AwayGoals { get; set; } = 0;

    // Stats
    public int HomeShots { get; set; } = 0;
    public int AwayShots { get; set; } = 0;
    public int HomeShotsOnTarget { get; set; } = 0;
    public int AwayShotsOnTarget { get; set; } = 0;
    public double HomePossession { get; set; } = 0.5;
    public double AwayPossession { get; set; } = 0.5;

    // Squads
    public SquadMatchState Home { get; set; } = new();
    public SquadMatchState Away { get; set; } = new();

    // All events that happened so far
    public List<MatchEvent> Events { get; set; } = new();

    // Cards and injuries, booked at full time
    public List<MatchIncident> Incidents { get; } = new();

    // Other matches on this matchday (pre-simmed, played back by minute)
    public List<SideMatchState> SideMatches { get; set; } = new();

    // Live top scorer table for the league (updated in memory as goals happen)
    public List<TopScorerEntry> TopScorers { get; set; } = new();
}

// Represents one pre-simmed match being shown in the sidebar
public class SideMatchState
{
    public int MatchRecordId { get; set; }
    public Team HomeTeam { get; set; } = null!;
    public Team AwayTeam { get; set; } = null!;
    public int HomeGoals { get; set; } = 0;
    public int AwayGoals { get; set; } = 0;
    public bool IsFinished { get; set; } = false;

    // All pre-simmed events — revealed one by one as CurrentMinute advances
    public List<MatchEvent> AllEvents { get; set; } = new();

    // Who played, for the statistics
    public List<Player> HomeLineup { get; set; } = new();
    public List<Player> AwayLineup { get; set; } = new();
    public List<MatchIncident> Incidents { get; set; } = new();
}

// For the live top scorer sidebar and the statistics of the season
public class TopScorerEntry
{
    public Player Player { get; set; } = null!;
    public Team Team { get; set; } = null!;
    public int Goals { get; set; }
    public int Assists { get; set; }
    public int Matches { get; set; }
    public int YellowCards { get; set; }
    public int RedCards { get; set; }
    // Matches of a goalkeeper without a goal against
    public int CleanSheets { get; set; }

    // Notes only exist for live matches
    public double RatingSum { get; set; }
    public int RatingCount { get; set; }
    public double? AverageRating => RatingCount > 0 ? RatingSum / RatingCount : null;
}