using System.Diagnostics;
using Floodlight.Core.Data;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Floodlight.CLI;

/// <summary>Commands without questions: world [target file], invented [target file], sides [file], simulate [seasons] [database].</summary>
internal static class WorldCommands
{
    public static int Run(string[] args)
    {
        switch (args[0])
        {
            case "world":
                BuildWorld(args.Length > 1 ? args[1] : PathService.RealWorldPath);
                return 0;
            case "invented":
                BuildInvented(args.Length > 1 ? args[1] : PathService.InventedWorldPath);
                return 0;
            case "sides":
                AddSides(args.Length > 1 ? args[1] : PathService.InventedWorldPath);
                return 0;
            case "simulate":
                return SeasonSimulation.Run(
                    args.Length > 1 ? int.Parse(args[1]) : 20,
                    args.Length > 2 ? args[2] : PathService.DataBasePath);
            default:
                Console.WriteLine($"Unknown command: {args[0]}. Known: world [file], invented [file], sides [file], simulate [seasons] [database]");
                return 1;
        }
    }

    /// <summary>Clubs for the European cups in a database from before the leagues in the background, everything else stays.</summary>
    private static void AddSides(string path)
    {
        using var context = new GameDbContext(path);
        int count = SideLeagueService.AddInvented(context, SideCountrySetup.Load(PathService.SideCountriesPath), NameList.Load(PathService.WorldNamesPath),
            new DateTime(2025, 7, 1), GetRealNames().ToHashSet(StringComparer.OrdinalIgnoreCase));
        Console.WriteLine($"{count} clubs added: {path}");
    }

    /// <summary>They only tell which names must not come up by chance.</summary>
    private static List<string> GetRealNames()
    {
        var forbidden = new List<string>();
        if (File.Exists(PathService.RealWorldPath))
        {
            using var real = new GameDbContext(PathService.RealWorldPath);
            // Clubs from leagues in the background are invented there too
            var sides = real.HasTable(SideLeague.TableName) ? real.SideLeagues.Select(s => s.LeagueId).ToHashSet() : new();
            var teams = real.Teams.Select(t => new { t.Id, t.Name, t.LeagueId }).ToList().Where(t => !sides.Contains(t.LeagueId ?? 0)).ToList();
            var ids = teams.Select(t => t.Id).ToHashSet();
            forbidden.AddRange(teams.Select(t => t.Name));
            forbidden.AddRange(real.Players.Select(p => new { p.FullName, p.TeamId }).ToList().Where(p => p.TeamId == null || ids.Contains(p.TeamId.Value)).Select(p => p.FullName));
        }
        else Console.WriteLine("Without the database with real names nobody checks for them.");
        return forbidden;
    }

    private static void BuildInvented(string target)
    {
        var forbidden = GetRealNames();
        Replace(target, temp => new InventedWorldBuilder(InventedWorld.Load(PathService.InventedNamesPath), WorldSetup.Load(PathService.WorldSetupPath),
            NameList.Load(PathService.WorldNamesPath), new DateTime(2025, 7, 1), forbidden).Build(temp));
    }

    private static void BuildWorld(string target)
    {
        string anstossPath = Path.Combine(PathService.DataRoot, "..", "DevData", "Anstoss 3", "Data.a3");

        Replace(target, temp => new WorldDatabaseBuilder(anstossPath, WorldSetup.Load(PathService.WorldSetupPath),
            NameList.Load(PathService.WorldNamesPath), new DateTime(2025, 7, 1)).Build(temp));
    }

    private static void Replace(string target, Action<string> build)
    {
        var watch = Stopwatch.StartNew();
        // An unfinished file must never replace a good one
        string temp = target + ".new";
        File.Delete(temp);
        build(temp);

        SqliteConnection.ClearAllPools();
        File.Move(temp, target, overwrite: true);

        using var context = new GameDbContext(target);
        var leagues = context.Leagues.Include(l => l.Country).Include(l => l.Teams).ThenInclude(t => t.Players)
            .AsNoTracking().OrderBy(l => l.Id).ToList();
        foreach (var league in leagues)
        {
            var players = league.Teams.SelectMany(t => t.Players).ToList();
            Console.WriteLine($"{league.Country.Name,-13} {league.Tier} {league.Name,-26} {league.Teams.Count,2} teams "
                + $"{players.Count,4} players, strength {players.Average(p => p.MainSkill):F1}, squads "
                + $"{league.Teams.Min(t => t.Players.Count)}-{league.Teams.Max(t => t.Players.Count)}");
        }
        Console.WriteLine($"{leagues.Count} leagues, {leagues.Sum(l => l.Teams.Count)} teams, "
            + $"{context.Players.Count()} players in {watch.Elapsed.TotalSeconds:F1} s: {target}");
    }
}
