// AttackResult.cs
namespace Floodlight.Core.Models;

public class AttackResult
{
    public int     Minute       { get; init; }
    public bool    IsGoal       { get; init; }
    public bool    IsOnTarget   { get; init; }
    public bool    IsHeader     { get; init; }
    public bool    IsPenalty    { get; init; }
    public bool    IsFreekick   { get; init; }
    public bool    IsHomeTeam   { get; init; }
    public string  Description  { get; init; } = string.Empty;
    public Player? MainPlayer   { get; init; }
    public Player? AssistPlayer { get; init; }
    public Player? KeeperPlayer { get; init; }
}