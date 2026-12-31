using System.Collections.Generic;

namespace Floodlight.Core.Models.Stadium;

public class StadiumSegment
{
    public SegmentLocation Location { get; set; }
    public SegmentType Type { get; set; }
    public int RowCount { get; set; }
    public int Capacity { get; set; }
    public bool IsCovered { get; set; }
    public RoofMaterial RoofMaterial { get; set; }
    public bool HasSupportPillars { get; set; }
    public float InclineAngle { get; set; }
    
    // Flexible property bag for future data
    public Dictionary<string, object> ExtendedData { get; set; } = new();
}
