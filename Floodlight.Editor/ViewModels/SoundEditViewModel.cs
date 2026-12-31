using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;
using Floodlight.Services;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

/// <summary>A button for one kind of sound, with the number of files.</summary>
public partial class SoundKindRow(SoundKind kind, string name) : ObservableObject
{
    public SoundKind Kind => kind;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Text))] private int _count;
    [ObservableProperty] private bool _isSelected;
    public string Text => Count == 0 ? name : $"{name} ({Count})";
    public string Name => name;
}

/// <summary>File is the name in the database, or the path of a sound for everybody. Path is empty if the file is missing.</summary>
public partial class SoundFileRow(string file, string path, string name) : ObservableObject
{
    public string File => file;
    public string Path => path;
    public string Name => path == "" ? name + "  " + Tr.T("(file is missing)") : name;
    [ObservableProperty] private bool _isPlaying;
}

/// <summary>The sounds of one club, or those for all clubs.</summary>
public partial class SoundEditViewModel : ViewModelBase
{
    private readonly WorldEditor? _editor;
    private readonly Team? _team;
    private readonly Action _onChanged;

    public List<SoundKindRow> Kinds { get; }
    [ObservableProperty] private SoundKindRow _selected;
    [ObservableProperty] private List<SoundFileRow> _files = [];
    [ObservableProperty] private string _hint = "";
    [ObservableProperty] private string _message = "";

    /// <summary>Without a club for everybody. These files are changed at once, they do not belong to a database.</summary>
    public SoundEditViewModel(WorldEditor? editor, Team? team, Action onChanged)
    {
        (_editor, _team, _onChanged) = (editor, team, onChanged);
        Kinds = (team == null ? Enum.GetValues<SoundKind>() : SoundLibrary.ClubKinds).Select(k => new SoundKindRow(k, GetName(k))).ToList();
        _selected = Kinds.First(k => k.Kind == (team == null ? SoundKind.Stadium : SoundKind.Goal));
        Refresh();
        // The player lives longer than this
        var weak = new WeakReference<SoundEditViewModel>(this);
        void Ended()
        {
            if (weak.TryGetTarget(out var sounds)) Dispatcher.UIThread.Post(() => OnPreviewEnded(sounds));
            else SoundPlayer.PreviewEnded -= Ended;
        }
        SoundPlayer.PreviewEnded += Ended;
    }

    public static string GetName(SoundKind kind) => kind switch
    {
        SoundKind.Music => Tr.T("Menu music"), SoundKind.MusicChristmas => Tr.T("Menu music at Christmas"), SoundKind.Whistle => Tr.T("Whistle: start"), SoundKind.WhistleHalfTime => Tr.T("Whistle: half-time"), SoundKind.WhistleEnd => Tr.T("Whistle: end"), SoundKind.Stadium => Tr.T("Stadium noise"), SoundKind.Entrance => Tr.T("Before kick-off"),
        SoundKind.Chant => Tr.T("Song"), SoundKind.Goal => Tr.T("Cheering for a goal"), SoundKind.Chance => Tr.T("Missed chance"), SoundKind.Anger => Tr.T("Anger of the fans"),
        SoundKind.Victory => Tr.T("After a win"), _ => Tr.T("After a defeat")
    };

    private static string GetUse(SoundKind kind) => kind switch
    {
        SoundKind.Music => Tr.T("Plays outside the matches in random order, everything once before it starts again. Short jokes between the songs are welcome."),
        SoundKind.MusicChristmas => Tr.T("From December 6th to 26th one of these plays now and then between the usual songs."),
        SoundKind.Whistle => Tr.T("The referee at the start. Also at half-time and at the end if there is no file for them."),
        SoundKind.WhistleHalfTime => Tr.T("The referee at half-time and before extra time."),
        SoundKind.WhistleEnd => Tr.T("The referee at the end of the match."),
        SoundKind.Stadium => Tr.T("Runs quietly during the whole match, the files flow into each other."),
        SoundKind.Entrance => Tr.T("When the home team comes onto the pitch."),
        SoundKind.Chant => Tr.T("Now and then, together with the songs in the text of the match."),
        SoundKind.Goal => Tr.T("When this club scores."),
        SoundKind.Chance => Tr.T("When a shot misses the goal."),
        SoundKind.Anger => Tr.T("After a goal of the guests, a missed penalty or a red card."),
        SoundKind.Victory => Tr.T("After a home win."),
        _ => Tr.T("After a home defeat.")
    };

    private List<string> GetNames(SoundKind kind) => _team == null ? SoundLibrary.GetStandard(kind) : ClubLooks.Get(_team).Sounds.GetValueOrDefault(kind) ?? [];

    public void Refresh()
    {
        foreach (var row in Kinds) (row.Count, row.IsSelected) = (GetNames(row.Kind).Count, row == Selected);
        Files = GetNames(Selected.Kind).Select(f => new SoundFileRow(f, _team == null ? f : ClubFiles.GetPath(f) ?? "", _team == null ? Path.GetFileNameWithoutExtension(f) : ClubFiles.GetTitle(f))).ToList();
        int standard = _team == null || Files.Count > 0 ? 0 : SoundLibrary.GetStandard(Selected.Kind).Count;
        Hint = GetUse(Selected.Kind) + (_team == null || Files.Count > 0 ? "" : " " + (standard == 0 ? Tr.T("There is nothing of this kind yet.")
            : Tr.F($"The club has nothing of its own, so the {standard} files for all clubs are used.")));
    }

    [RelayCommand]
    private void Select(SoundKindRow? row)
    {
        if (row == null) return;
        SoundPlayer.Preview(null);
        Selected = row;
        Message = "";
        Refresh();
    }

    public void Add(IEnumerable<string> paths)
    {
        Message = "";
        foreach (string path in paths)
            try
            {
                if (SoundConverter.GetPlayable(path) == null) throw new InvalidDataException(Tr.F($"Windows cannot play {Path.GetFileName(path)}. Please convert it to MP3."));
                if (_team == null) SoundLibrary.AddStandard(Selected.Kind, path);
                else
                {
                    string file = ClubFiles.Import(path, _team.Name, ClubFiles.SoundTypes);
                    if (!GetNames(Selected.Kind).Contains(file)) Change(list => list.Add(file));
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Message = ex.Message;
            }
        Refresh();
    }

    private void Change(Action<List<string>> change)
    {
        var kind = Selected.Kind;
        _editor!.ChangeLook(_team!, look =>
        {
            var list = look.Sounds.GetValueOrDefault(kind) ?? [];
            change(list);
            if (list.Count == 0) look.Sounds.Remove(kind);
            else look.Sounds[kind] = list;
        });
        _onChanged();
    }

    [RelayCommand]
    private void Remove(SoundFileRow? row)
    {
        if (row == null) return;
        SoundPlayer.Preview(null);
        Message = "";
        try
        {
            // The file of a club stays, other databases and saved games may use it
            if (_team == null) Delete(row.File);
            else Change(list => list.Remove(row.File));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = Tr.T("The file is still in use. Please try it again in a moment.");
        }
        Refresh();
    }

    /// <summary>A sound that was just stopped keeps its file for a moment.</summary>
    private static void Delete(string path)
    {
        for (int i = 0; i < 10; i++)
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
        File.Delete(path);
    }

    private static void OnPreviewEnded(SoundEditViewModel sounds)
    {
        foreach (var row in sounds.Files) row.IsPlaying = false;
    }

    /// <summary>The second click stops it.</summary>
    [RelayCommand]
    private void Listen(SoundFileRow? row)
    {
        if (row == null || row.Path == "") return;
        bool isStarting = !row.IsPlaying;
        foreach (var other in Files) other.IsPlaying = false;
        row.IsPlaying = isStarting;
        SoundPlayer.Preview(isStarting ? row.Path : null);
    }
}
