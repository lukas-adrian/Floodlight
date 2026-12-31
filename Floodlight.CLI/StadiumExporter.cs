using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Services;

namespace Floodlight.CLI;

public class StadiumExporter
{
    public static void Export()
    {
        var stadiums = StadiumLibrary.GetDefaultStadiums();

        var options = new JsonSerializerOptions 
        { 
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };
        
        string jsonString = JsonSerializer.Serialize(stadiums, options);

        // Save to a file in the project root so it's easy to find
        string outputPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stadiums.json");
        File.WriteAllText(outputPath, jsonString);

        Console.WriteLine($"Successfully exported {stadiums.Count} stadiums to:");
        Console.WriteLine(outputPath);
        Console.WriteLine();
        Console.WriteLine("--- JSON PREVIEW ---");
        Console.WriteLine(jsonString);
    }
}
