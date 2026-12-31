using System;

namespace Floodlight.Core.Models;

public class Coach
{
    public int Id { get; set; }
    public string Name { get; set; }
    public DateTime DateOfBirth { get; set; }
    
    // FIX: Foreign key should be nullable
    public int? NationalityId { get; set; }
}
