using System;
using System.IO;
using Floodlight.Core.Services;
using Floodlight.CLI;

// With arguments no questions are asked: "world" builds the start database
if (args.Length > 0) return WorldCommands.Run(args);

Console.WriteLine("--- Floodlight Data Importer ---");
Console.WriteLine("Select Import Mode:");
Console.WriteLine("1. CSV (Default)");
Console.WriteLine("2. Anstoss 3");
Console.Write("> ");
var choice = Console.ReadLine();

string exePath = AppDomain.CurrentDomain.BaseDirectory;
string dbPath = Path.Combine(exePath, "floodlight.db");

// Delete the old database file if it exists
if (File.Exists(dbPath))
{
    Console.WriteLine("Deleting old database file...");
    File.Delete(dbPath);
}

if (choice == "2")
{
    // Anstoss 3 Import
    string a3DataPath = @"D:\Development\AdiTools\Floodlight\DevData\Anstoss 3\Data.a3";
    
    if (!Directory.Exists(a3DataPath))
    {
        Console.WriteLine($"[FATAL] Anstoss 3 Data folder not found at: {a3DataPath}");
        return 1;
    }

    var importer = new Anstoss3Importer(a3DataPath, dbPath);
    importer.Import();
}
else
{
    // CSV Import (Default)
    string csvDataPath = Path.Combine(exePath, "Data"); 
    
    if (!Directory.Exists(csvDataPath))
    {
        Console.WriteLine($"[FATAL] CSV Data folder not found at: {csvDataPath}");
        return 1;
    }

    var importer = new CsvImporter(csvDataPath, dbPath);
    importer.Import();
}

Console.WriteLine($"\nDatabase created at: {dbPath}");
Console.WriteLine("Press any key to exit.");
Console.ReadKey();
return 0;
