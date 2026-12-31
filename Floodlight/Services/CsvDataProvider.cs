using System; // FIX: Added for AppDomain
using System.IO;
using System.Threading.Tasks;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Models;
using Floodlight.Core.Services; 

namespace Floodlight.Services;

public class CsvDataProvider : IDataProvider
{
    public Task<GameWorld> LoadGameWorldAsync()
    {
        // This runs synchronously for now, but the interface is async for future-proofing (e.g., SQLite)
        
        // Assumes a "Data" folder in the same directory as the main executable
        string exePath = AppDomain.CurrentDomain.BaseDirectory;
        string dataPath = Path.Combine(exePath, "Data");
        string dbPath = Path.Combine(exePath, "floodlight.db");

        if (!Directory.Exists(dataPath))
        {
            // In a real app, you'd show an error message to the user
            // For now, we'll return an empty world
            System.Diagnostics.Debug.WriteLine($"[FATAL] Data folder not found at: {dataPath}");
            return Task.FromResult(new GameWorld());
        }

        var importer = new CsvImporter(dataPath, dbPath);
        
        // If the DB doesn't exist, run the import. Otherwise, just load from DB.
        // For now, we'll just run the import every time to be safe during development.
        // In the future, we'll check File.Exists(dbPath).
        importer.Import();
        
        // TODO: Load the GameWorld from the SQLite database
        // For now, we return an empty world because we haven't implemented the "Load from DB" logic yet.
        // The next step is to implement a DbDataProvider that reads from SQLite.
        return Task.FromResult(new GameWorld());
    }
}
