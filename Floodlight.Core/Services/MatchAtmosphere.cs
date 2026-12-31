using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>Line for the ticker. Sound is a file name or empty.</summary>
public record AtmosphereLine(string Text, bool IsChant, bool IsHomeTeam, TickerDetail Detail, string Sound = "");

/// <summary>Chants and sentences for a live match. Only text and sound, nothing here changes the match.</summary>
public class MatchAtmosphere(MatchTextCatalog chants, MatchTextCatalog comments, Random random)
{
    private const int MinutesBetweenChants = 5;
    private const int MinutesBetweenComments = 4;
    private const double ChantChance = 0.35;
    private const double CommentChance = 0.4;
    // The home fans are more and louder
    private const double HomeShare = 0.7;
    private const int LateMinute = 85;
    private const int HighLead = 3;

    private readonly HashSet<MatchText> _used = new();
    private MatchText? _last;
    private int _lastChant;
    private int _lastComment;

    /// <summary>"1.FC Example 05" becomes "Example".</summary>
    public static string GetShortName(string name)
    {
        var words = name.Replace("1.", "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !w.All(char.IsDigit) && w != "II" && !(w.Length <= 4 && w.Count(char.IsUpper) >= 2)).ToList();
        return words.Count == 0 ? name : string.Join(" ", words);
    }

    public List<AtmosphereLine> GetLines(LiveMatchState state, IEnumerable<MatchEvent> events, Team home, Team away)
    {
        var lines = new List<AtmosphereLine>();
        int minute = state.CurrentMinute;

        void Add(bool isChant, string situation, bool isHome, TickerDetail detail, Player? player = null)
        {
            var (team, opponent) = isHome ? (home, away) : (away, home);
            if ((isChant ? chants : comments).Pick(situation, team.Id, minute, _used, random) is not { } text || text == _last) return;
            _used.Add(text);
            _last = text;
            var pitch = (isHome ? state.Home : state.Away).PitchPlayers.Where(p => p.IsOnPitch).Select(p => p.Player).ToList();
            player ??= pitch.Count > 0 ? pitch[random.Next(pitch.Count)] : null;
            // Nobody sings the whole name
            string line = MatchTextCatalog.GetText(text).Replace("{team}", isChant ? GetShortName(team.Name) : team.Name)
                .Replace("{opponent}", isChant ? GetShortName(opponent.Name) : opponent.Name)
                .Replace("{player}", player?.ShortName ?? team.Name).Replace("{minute}", minute.ToString())
                .Replace("{score}", $"{state.HomeGoals}:{state.AwayGoals}");
            lines.Add(new AtmosphereLine(line, isChant, isHome, detail, text.Sound));
            if (isChant) _lastChant = minute;
            else _lastComment = minute;
        }

        // What has just happened. The scorer of an own goal belongs to the other team
        foreach (var ev in events)
        {
            bool isHome = ev.IsHomeTeam;
            int difference = (state.HomeGoals - state.AwayGoals) * (isHome ? 1 : -1);
            switch (ev.Type)
            {
                case MatchEventType.Goal:
                    string goal = difference == 0 ? "equaliser" : minute >= LateMinute && difference == 1 ? "late_goal" : "goal";
                    Add(false, goal, isHome, TickerDetail.Full, ev.MainPlayer);
                    Add(true, goal, isHome, TickerDetail.Normal, ev.MainPlayer);
                    if (random.NextDouble() < 0.4) Add(true, "conceded", !isHome, TickerDetail.Full);
                    break;
                case MatchEventType.OwnGoal:
                    Add(false, "own_goal", isHome, TickerDetail.Full, ev.MainPlayer);
                    break;
                case MatchEventType.PenaltyMissed:
                    Add(false, "penalty_missed", isHome, TickerDetail.Full, ev.MainPlayer);
                    break;
                case MatchEventType.Miss when random.NextDouble() < 0.3:
                    Add(false, "miss", isHome, TickerDetail.Full, ev.MainPlayer);
                    if (random.NextDouble() < 0.3) Add(true, "opponent_miss", !isHome, TickerDetail.Full);
                    break;
                case MatchEventType.YellowCard when random.NextDouble() < 0.5:
                    Add(false, "yellow", isHome, TickerDetail.Full, ev.MainPlayer);
                    break;
                case MatchEventType.RedCard or MatchEventType.YellowRedCard:
                    Add(false, "red", isHome, TickerDetail.Full, ev.MainPlayer);
                    Add(true, "opponent_red", !isHome, TickerDetail.Normal, ev.MainPlayer);
                    break;
                case MatchEventType.Injury:
                    Add(true, "injury", isHome, TickerDetail.Full, ev.MainPlayer);
                    break;
            }
        }

        bool isHomeSide = random.NextDouble() < HomeShare;
        int lead = (state.HomeGoals - state.AwayGoals) * (isHomeSide ? 1 : -1);
        if (minute == 1)
        {
            Add(false, "kickoff", true, TickerDetail.Normal);
            Add(true, "kickoff", true, TickerDetail.Normal);
        }
        else if (state.IsFinished)
        {
            string result = (state.HomeGoals - state.AwayGoals, (state.HomePenalties ?? 0) - (state.AwayPenalties ?? 0)) switch
            {
                (> 0, _) or (0, > 0) => "won", (0, 0) => "drawn", _ => "lost"
            };
            bool isHomeWinner = result != "lost";
            Add(true, result == "drawn" ? "drawn" : "won", isHomeWinner, TickerDetail.Normal);
            Add(false, result, true, TickerDetail.Normal);
        }
        else if (state.IsHalfTime)
        {
            string half = lead > 0 ? "half_leading" : lead < 0 ? "half_behind" : "half_level";
            Add(true, half, isHomeSide, TickerDetail.Full);
            Add(false, half, isHomeSide, TickerDetail.Normal);
        }
        else
        {
            string situation = lead >= HighLead ? "high_lead" : lead > 0 ? "leading" : lead == 0 ? "level" : lead <= -HighLead ? "far_behind" : "behind";
            // Every second one also with less text
            if (minute - _lastChant >= MinutesBetweenChants && random.NextDouble() < ChantChance)
                Add(true, situation, isHomeSide, random.Next(2) == 0 ? TickerDetail.Normal : TickerDetail.Full);
            if (minute - _lastComment >= MinutesBetweenComments && random.NextDouble() < CommentChance)
                Add(false, situation, isHomeSide, TickerDetail.Full);
        }
        return lines;
    }
}
