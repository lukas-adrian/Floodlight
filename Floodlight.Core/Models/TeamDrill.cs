namespace Floodlight.Core.Models;

/// <summary>
/// How well the managed team has rehearsed its tactics, 0 to 100. Every unit helps at once, but it is forgotten
/// again without training. The skills of the players grow much slower and stay.
/// </summary>
public class TeamDrill
{
    // Points of strength for a tactic that is rehearsed completely
    public const double MaxBonus = 20;
    // Share of what is still missing that one unit brings, five units a week for three weeks are about 60
    private const double PerUnit = 0.06;
    // What is left after a day, about 90 % after a week
    private const double PerDay = 0.985;

    public double Pressing { get; set; }
    public double OffsideTrap { get; set; }

    public void Train(string trainingType)
    {
        if (trainingType == "Pressing") Pressing += (100 - Pressing) * PerUnit;
        if (trainingType == "OffsideTrap") OffsideTrap += (100 - OffsideTrap) * PerUnit;
    }

    public void Fade()
    {
        Pressing *= PerDay;
        OffsideTrap *= PerDay;
    }
}
