using System.Text.Json.Serialization;

namespace Floodlight.Core.Models;

/// <summary>How often a player has taken penalties, free kicks and corners, and how many goals came from them.</summary>
public class SetPieceRecord
{
    public int Penalties { get; set; }
    public int PenaltyGoals { get; set; }
    public int FreeKicks { get; set; }
    public int FreeKickGoals { get; set; }
    public int Corners { get; set; }
    public int CornerGoals { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Penalties + FreeKicks + Corners == 0;

    public (int Attempts, int Goals) Get(TeamRole role) => role switch
    {
        TeamRole.Penalties => (Penalties, PenaltyGoals),
        TeamRole.FreeKicks => (FreeKicks, FreeKickGoals),
        TeamRole.Corners   => (Corners, CornerGoals),
        _                  => (0, 0)
    };

    public void Add(TeamRole role, bool isGoal)
    {
        int goal = isGoal ? 1 : 0;
        switch (role)
        {
            case TeamRole.Penalties: Penalties++; PenaltyGoals += goal; break;
            case TeamRole.FreeKicks: FreeKicks++; FreeKickGoals += goal; break;
            case TeamRole.Corners:   Corners++; CornerGoals += goal; break;
        }
    }
}
