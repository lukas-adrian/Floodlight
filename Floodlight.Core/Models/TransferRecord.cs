namespace Floodlight.Core.Models;

public enum TransferKind
{
    Sale,
    Loan,
    LoanEnd
}

/// <summary>Transfer in the save, the stations of a player.</summary>
public class TransferRecord
{
    public int Id { get; set; }
    public DateTime Date { get; set; }
    public int PlayerId { get; set; }
    // Null for a player without a club
    public int? FromTeamId { get; set; }
    public int ToTeamId { get; set; }
    public long Fee { get; set; }
    public TransferKind Kind { get; set; }
}
