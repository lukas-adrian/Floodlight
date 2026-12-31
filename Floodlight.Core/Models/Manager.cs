namespace Floodlight.Core.Models;

public class Manager
{
    public int Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}";
    public DateTime BirthDate { get; set; }
    public string Nationality { get; set; } = string.Empty;
    public int CurrentTeamId { get; set; }
}