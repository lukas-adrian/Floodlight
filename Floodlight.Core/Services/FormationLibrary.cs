using Floodlight.Core.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;

namespace Floodlight.Core.Services
{
    public class FormationDto
    {
        public string Name { get; set; }
        public string Remark { get; set; }
        public List<FormationSlotDto> Slots { get; set; }
    }

    public class FormationSlotDto
    {
        public string Zone { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
    }

    public static class FormationLibrary
    {
        public static List<Formation> GetDefaultFormations()
        {
            var formations = new List<Formation>();
            
            // Path to JSON files
            string formationsPath = Path.Combine(AppContext.BaseDirectory, "Data", "Formations");
            
            // Fallback for development if running from bin
            if (!Directory.Exists(formationsPath))
            {
                formationsPath = Path.Combine(AppContext.BaseDirectory, "../../../Floodlight/Data/Formations");
                // Or try the absolute path you provided earlier if needed
                if (!Directory.Exists(formationsPath))
                {
                    formationsPath = PathService.FormationsFolderPath;
                }
            }

            if (Directory.Exists(formationsPath))
            {
                var files = Directory.GetFiles(formationsPath, "*.json");
                foreach (var file in files)
                {
                    if (Load(file) is { } formation) formations.Add(formation);
                }
            }
            else
            {
                Console.WriteLine($"Formations directory not found: {formationsPath}");
                // Fallback: Return at least one hardcoded formation so the app doesn't crash
                var f442 = new Formation { Name = "4-4-2 (Fallback)" };
                f442.Slots.Add(new FormationSlot { Zone = TacticalZone.Goalkeeper, Position = new Vector2(0.5f, 0.95f) });
                formations.Add(f442);
            }

            // --- FIX: Add "Custom" formation placeholder ---
            formations.Add(new Formation { Name = "Custom" });

            return formations;
        }

        /// <summary>One file, null if it cannot be read.</summary>
        internal static Formation? Load(string file)
        {
            try
            {
                var dto = JsonSerializer.Deserialize<FormationDto>(File.ReadAllText(file));
                if (dto == null) return null;

                var formation = new Formation { Name = dto.Name };
                foreach (var slotDto in dto.Slots)
                {
                    if (Enum.TryParse<TacticalZone>(slotDto.Zone, out var zone))
                    {
                        formation.Slots.Add(new FormationSlot
                        {
                            Zone = zone,
                            // Share of the pitch from 0 to 1, as the lineup screen expects it
                            Position = new Vector2(slotDto.X, slotDto.Y)
                        });
                    }
                }
                return formation;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading formation {file}: {ex.Message}");
                return null;
            }
        }
    }
}
