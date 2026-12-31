namespace Floodlight.Core.Models;

public static class PitchConstants
{
    // Logical Coordinate System (0-100 X, 0-200 Y)
    public const float LogicalWidth = 100f;
    public const float LogicalHeight = 200f;
    
    public const double DesignWidth = 1600.0;
    public const double DesignHeight = 900.0;

    // Visual Card Dimensions (used for centering calculations)
    // These should match the XAML dimensions (150x50)
    public const double CardWidth = 120.0;
    public const double CardHeight = 63.0;
    
    public const double CenterCircleDiameter = 100.0;
    
    public const double LeftOffset = 0.124;
    public const double RightOffset = 0.118;
    public const double TopOffset = 0.094;
    public const double BottomOffset = 0.086;
    
    // Additional margin for the empty grass between the wooden frame and the actual white pitch lines.
    // 0.05 = 5% of the *image* width/height is the margin.
    public const double SidelineMarginX = 0.0; 
    public const double SidelineMarginY = 0.0;
    
    // Fonts
    public const double FontNameSize = 15.0;
    public const double FontRatingSize = 14.0;
    public const double FontZoneSize = 14.0;
    public const double FontSkillSize = 10.0;
    
    // Skill badges
    public const double SkillBadgeWidth = 13.0;
    public const double SkillBadgeHeight = 12.0;
}
