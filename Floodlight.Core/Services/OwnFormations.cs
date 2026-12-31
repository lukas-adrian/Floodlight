using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Floodlight.Core.Models;

namespace Floodlight.Core.Services;

/// <summary>
/// Formations the player has saved himself, for all saves. They have a folder of their own,
/// so the computer clubs only use the normal ones.
/// </summary>
public static class OwnFormations
{
    private static string Folder => PathService.OwnFormationsPath;

    public static List<Formation> GetAll() => ReadFiles().Select(f => f.Formation).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public static void Save(string name, IEnumerable<FormationSlot> slots)
    {
        Directory.CreateDirectory(Folder);
        Write(GetFreePath(name), name, slots);
    }

    public static void Rename(string oldName, string newName)
    {
        foreach (var (path, formation) in ReadFiles().Where(f => f.Formation.Name == oldName).ToList())
        {
            Write(GetFreePath(newName), newName, formation.Slots);
            File.Delete(path);
        }
    }

    public static void Delete(string name)
    {
        foreach (var (path, _) in ReadFiles().Where(f => f.Formation.Name == name).ToList()) File.Delete(path);
    }

    private static List<(string Path, Formation Formation)> ReadFiles() => !Directory.Exists(Folder) ? []
        : Directory.GetFiles(Folder, "*.json").Select(path => (path, Formation: FormationLibrary.Load(path)))
            .Where(f => f.Formation is { Slots.Count: 11 }).Select(f => (f.path, f.Formation!)).ToList();

    private static void Write(string path, string name, IEnumerable<FormationSlot> slots) =>
        File.WriteAllText(path, JsonSerializer.Serialize(new FormationDto
        {
            Name = name, Remark = "",
            Slots = slots.Select(s => new FormationSlotDto { Zone = s.Zone.ToString(), X = s.Position.X, Y = s.Position.Y }).ToList()
        }, new JsonSerializerOptions { WriteIndented = true }));

    // Two names can lead to the same file name
    private static string GetFreePath(string name)
    {
        string file = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        string path = Path.Combine(Folder, $"{file}.json");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"{file} {i}.json");
        return path;
    }
}
