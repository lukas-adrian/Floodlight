namespace Floodlight.Core.Models;

public enum TrainingIntensity
{
    Easy,
    Medium,
    Hard,
    // On his own after an injury or without condition: no ball, no form, but hardly tiring
    Rebuild
}

/// <summary>What one player does differently from the team.</summary>
public class PlayerTraining
{
    public TrainingIntensity Intensity { get; set; } = TrainingIntensity.Medium;
    public SkillType? Focus { get; set; }
    // Learns another position instead of a skill
    public Position? NewPosition { get; set; }
    // What he forgets when he learns one more skill than he can keep, null = what fits his position least
    public SkillType? Forget { get; set; }
    // Only for this week
    public bool HasExtraShift { get; set; }
    // He needed it when it was ordered, so he does not mind for the whole week
    public bool IsShiftFair { get; set; }
    // Plays with the youth on Sunday if he had no match, ends with his next match
    public bool PlaysWithYouth { get; set; }
}

/// <summary>Individual training of the managed team. Stored as a part of TransferState.</summary>
public class IndividualPlan
{
    public Dictionary<int, PlayerTraining> Players { get; set; } = new();

    // Intensity after the last match by minutes, null = the setting of the player counts
    public TrainingIntensity? AfterFullMatch { get; set; }
    public TrainingIntensity? AfterHalfMatch { get; set; }
    public TrainingIntensity? AfterShortMatch { get; set; }
    public TrainingIntensity? WithoutMatch { get; set; }

    public DateTime? LastMatch { get; set; }
    // Player id and minutes in the last match
    public Dictionary<int, int> LastMinutes { get; set; } = new();

    // Of the whole team
    public TeamDrill Drill { get; set; } = new();

    public PlayerTraining Get(Player player)
    {
        if (!Players.TryGetValue(player.Id, out var training)) Players[player.Id] = training = new PlayerTraining();
        return training;
    }
}
