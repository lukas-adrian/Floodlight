using System.Collections.Generic;
using System.Numerics;

namespace Floodlight.Core.Models.Stadium;

public class Stadium
{
    public string Name { get; set; }
    public List<StadiumSegment> Segments { get; set; } = new();
    public Vector2 PitchDimensions { get; set; } = new(105, 68);
    public bool HasRunningTrack { get; set; }
    public string PrimaryColor { get; set; }
    public ConcreteTexture ConcreteTexture { get; set; }
    public FloodlightType FloodlightType { get; set; }
    public GoalPostType GoalPostType { get; set; }
    public ScoreboardType ScoreboardType { get; set; }
    
    // Flexible property bag for future data
    public Dictionary<string, object> ExtendedData { get; set; } = new();
}
