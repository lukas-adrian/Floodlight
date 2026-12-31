using System.Collections.Generic;

namespace Floodlight.Core.Models;

public class Country
{
    public int Id { get; set; }
    public string Name { get; set; }
    
    // FIX: These properties are not in the source CSV, so they must be nullable.
    public string? Confederation { get; set; }
    public string? Code { get; set; }

    public List<League> Leagues { get; set; } = new();
}
