using System;

namespace Floodlight.Core.Services;

/// <summary>
/// How a match note is shown. The game always counts from 1 (terrible) to 10 (world class),
/// school grades go from 1 (very good) to 6 (terrible) and are only made for the screen.
/// </summary>
public static class MatchNoteText
{
    // Setting of the player
    public static bool IsSchoolGrade { get; set; } = true;

    /// <summary>6.0 is average in both: 3.5 as a school grade.</summary>
    public static double ToSchoolGrade(double note) => Math.Clamp(3.5 - (note - 6.0) * 5 / 7, 1.0, 6.0);

    public static string Get(double note, string format = "0.0") => (IsSchoolGrade ? ToSchoolGrade(note) : note).ToString(format);
}
