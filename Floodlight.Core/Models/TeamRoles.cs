namespace Floodlight.Core.Models;

public enum TeamRole
{
    Captain,
    Penalties,
    FreeKicks,
    Corners
}

/// <summary>Captain and takers of set pieces. Null = the best player on the pitch does it.</summary>
public class TeamRoles
{
    public int? CaptainId { get; set; }
    public int? PenaltyTakerId { get; set; }
    public int? FreeKickTakerId { get; set; }
    public int? CornerTakerId { get; set; }

    public int? Get(TeamRole role) => role switch
    {
        TeamRole.Captain   => CaptainId,
        TeamRole.Penalties => PenaltyTakerId,
        TeamRole.FreeKicks => FreeKickTakerId,
        _                  => CornerTakerId
    };

    public void Set(TeamRole role, int? playerId)
    {
        switch (role)
        {
            case TeamRole.Captain:   CaptainId = playerId; break;
            case TeamRole.Penalties: PenaltyTakerId = playerId; break;
            case TeamRole.FreeKicks: FreeKickTakerId = playerId; break;
            default:                 CornerTakerId = playerId; break;
        }
    }
}
