using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.Editor.ViewModels;

/// <summary>Pictures and sounds of one database, its check, and the file for passing it on.</summary>
public partial class DatabasesViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsPackOpen))] private WorldRow? _packSource;
    [ObservableProperty] private string _packTitle = string.Empty;
    [ObservableProperty] private string _packFolder = string.Empty;
    [ObservableProperty] private List<string> _packCounts = [];
    // Most of the space is needed by the stadiums
    [ObservableProperty] private bool _withStadiums = true;
    [ObservableProperty] private bool _canRepair;
    public bool IsPackOpen => PackSource != null;

    // Start of a new game with this database
    [ObservableProperty] private decimal? _startYear;
    [ObservableProperty] private bool _keepsAge = true;
    [ObservableProperty] private string _startText = string.Empty;
    [ObservableProperty] private bool _canMove;
    private const int YoungestAverage = 20, OldestAverage = 33;
    public int FirstYear => WorldYear.First;
    public int LastYear => WorldYear.Last;

    partial void OnStartYearChanged(decimal? value) => ShowStart();
    partial void OnKeepsAgeChanged(bool value) => ShowStart();

    private void ShowStart()
    {
        CanMove = false;
        if (PackSource is not { } row) return;
        // Not a year while somebody is typing
        if (StartYear is not { } value || value != Math.Floor(value) || value < FirstYear || value > LastYear)
        {
            StartText = Tr.F($"A year from {FirstYear} to {LastYear}");
            return;
        }
        int year = (int)value;
        double age = WorldYear.GetAverageAge(row.World.Path, KeepsAge ? row.World.Year : year);
        StartText = Tr.F($"The game begins on 1 July {year}, the players are {age:0.0} years old on average then.");
        // The check would take these dates of birth for mistakes
        bool isPossible = age is >= YoungestAverage and <= OldestAverage;
        if (!isPossible) StartText += " " + Tr.T("That does not fit, choose another year or keep their age.");
        CanMove = isPossible && year != row.World.Year;
    }

    [RelayCommand]
    private async Task MoveStart()
    {
        if (!CanMove || PackSource is not { } old) return;
        var (year, keepsAge) = ((int)StartYear!.Value, KeepsAge);
        await Run(row =>
        {
            WorldYear.Move(row.World.Path, year, keepsAge);
            return (Tr.F($"New games with this database begin in July {year}."), null);
        });
        ShowWorlds();
        if (IsError) return;
        PackSource = old with { World = old.World with { Year = year } };
        ShowStart();
    }

    private static string GetName(PackKind kind) => kind switch
    {
        PackKind.Badges => Tr.T("Crests"), PackKind.Shirts => Tr.T("Shirts"), PackKind.Stadiums => Tr.T("Pictures of stadiums"), _ => Tr.T("Goal anthems")
    };

    [RelayCommand]
    private void OpenPack(WorldRow? row)
    {
        if (row == null || IsImporting) return;
        CopySource = null;
        PackSource = row;
        PackTitle = Tr.F($"Data set of \"{row.Name}\"");
        CanRepair = false;
        (KeepsAge, StartYear) = (true, row.World.Year);
        ShowStart();
        Show("");
        ShowPack();
    }

    [RelayCommand]
    private void ClosePack()
    {
        PackSource = null;
        Show("");
    }

    private void ShowPack()
    {
        if (PackSource is not { } row) return;
        PackFolder = WorldPack.GetFolder(row.Name);
        PackCounts = WorldPack.Count(row.World).Select(c => Tr.F($"{GetName(c.Kind)}: {c.Clubs:N0} of {c.Teams:N0} clubs")).ToList();
    }

    /// <summary>With the folders for the files, so everybody sees where they belong.</summary>
    public string? CreatePackFolder()
    {
        if (PackSource == null) return null;
        try
        {
            foreach (var kind in Enum.GetValues<PackKind>()) Directory.CreateDirectory(Path.Combine(PackFolder, WorldPack.GetFolderName(kind)));
            return PackFolder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(ex.Message, true);
            return null;
        }
    }

    /// <summary>Everything here takes a while and works with foreign files.</summary>
    private async Task Run(Func<WorldRow, (string Message, List<string>? Notes)> work)
    {
        if (PackSource is not { } row || IsImporting) return;
        IsImporting = true;
        Show("");
        try
        {
            var (message, notes) = await Task.Run(() => work(row));
            Show(message, notes: notes);
        }
        catch (Exception ex)
        {
            Show(ex.Message, true);
        }
        IsImporting = false;
        ShowPack();
    }

    public Task TakePictures(string folder) => Run(row =>
    {
        string pictures = WorldPack.FindPictures(folder) ?? throw new InvalidDataException(Tr.T("There are no pictures of We Are Football in this folder."));
        int count = WorldPack.CopyFrom(pictures, row.World, Enum.GetValues<PackKind>().Where(k => k != PackKind.Stadiums || WithStadiums));
        return (Tr.F($"{count:N0} files copied."), null);
    });

    public Task Export(string path) => Run(row =>
    {
        WorldPack.Export(row.World, path);
        return (Tr.F($"{Path.GetFileName(path)} is ready, {new FileInfo(path).Length / 1_000_000:N0} MB."), null);
    });

    [RelayCommand]
    private async Task CheckWorld()
    {
        bool isFine = true;
        await Run(row =>
        {
            var check = WorldCheck.Check(row.World.Path);
            if (check.Errors.Count > 0) throw new InvalidDataException(string.Join(" ", check.Errors));
            isFine = check.Repairs.Count == 0;
            return (isFine ? Tr.T("The database is fine.") : Tr.T("The game can start with this database, it puts these things right in every new game:"), check.Repairs);
        });
        CanRepair = !isFine && !IsError;
    }

    [RelayCommand]
    private async Task RepairWorld()
    {
        await Run(row =>
        {
            var world = WorldLibrary.MakeOwn(row.World);
            string copy = WorldLibrary.KeepCopy(world);
            var check = WorldCheck.Repair(world.Path, true);
            if (check.Errors.Count > 0) throw new InvalidDataException(string.Join(" ", check.Errors));
            return (Tr.F($"The database is repaired. The old one is still there as \"{Path.GetFileName(copy)}\"."), check.Repairs);
        });
        CanRepair = false;
        ShowWorlds();
    }

    /// <summary>A file that somebody else has made with <see cref="Export"/>.</summary>
    public async Task ReadPack(string path)
    {
        if (IsImporting) return;
        PackSource = null;
        CopySource = null;
        IsImporting = true;
        Show("");
        try
        {
            var (world, notes) = await Task.Run(() => WorldPack.Import(path));
            Show(Tr.F($"\"{world.Name}\" is ready. You can choose it in the game when you start a new game."),
                notes: notes.Count == 0 ? null : [Tr.F($"Put right: {string.Join(", ", notes)}")]);
        }
        catch (Exception ex)
        {
            Show(Tr.F($"The import has failed: {ex.Message}"), true);
        }
        IsImporting = false;
        ShowWorlds();
        Check();
    }
}
