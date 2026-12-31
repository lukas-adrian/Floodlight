namespace Floodlight.Core.Models;

/// <summary>Result of the check at the end of a season. Amounts are positive.</summary>
public record LicenceCheck(int Year, long Required, long Balance, long Fine, int Points);

/// <summary>What the association demands of the managed club, and its donations. Stored as a part of TransferState.</summary>
public class Licence
{
    // Season the condition is valid for
    public int Year { get; set; }
    // Balance the club needs at the end of this season, null = no condition
    public long? RequiredBalance { get; set; }
    // The visit in winter has already taken place in this season
    public int WarnedYear { get; set; }
    // The last one first
    public List<LicenceCheck> Checks { get; set; } = new();

    public int DonationYear { get; set; }
    public long Donated { get; set; }
}
