using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;

namespace Floodlight.ViewModels;

public record FormationTile(Formation Formation, bool IsSelected, FormationPickerViewModel Picker)
{
    public string Name => Formation.Name;
}

/// <summary>Window of the button "Formation": choose one, save the present lineup as an own one, rename and delete.</summary>
public partial class FormationPickerViewModel(FormationViewModel lineup) : ViewModelBase
{
    private const int MaxNameLength = 40;

    [ObservableProperty] private List<FormationTile> _tiles = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaved))]
    private List<FormationTile> _savedTiles = [];
    public bool HasSaved => SavedTiles.Count > 0;

    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _message = "";

    // The formation whose name is being changed, or the one that is deleted with the next click
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameTitle))]
    [NotifyPropertyChangedFor(nameof(NameButton))]
    private Formation? _renamed;
    private Formation? _toDelete;

    public string NameTitle => Renamed == null ? Tr.T("Save the present lineup as an own formation") : Tr.F($"New name for {Renamed.Name}");
    public string NameButton => Renamed == null ? Tr.T("Save") : Tr.T("Rename");

    // Closes the window
    public Action? Chosen { get; set; }

    public void Open()
    {
        (Renamed, _toDelete, NewName, Message) = (null, null, "", "");
        Refresh();
    }

    private void Refresh()
    {
        List<FormationTile> Create(IEnumerable<Formation> formations) =>
            formations.Where(f => f.Slots.Count > 0).Select(f => new FormationTile(f, f == lineup.SelectedFormation, this)).ToList();
        Tiles = Create(lineup.AvailableFormations);
        SavedTiles = Create(lineup.SavedFormations);
    }

    [RelayCommand]
    private void Choose(FormationTile tile)
    {
        lineup.ChooseFormation(tile.Formation);
        Chosen?.Invoke();
    }

    [RelayCommand]
    private void StartRename(FormationTile tile)
    {
        (Renamed, _toDelete, NewName, Message) = (tile.Formation, null, tile.Name, "");
    }

    [RelayCommand]
    private void Delete(FormationTile tile)
    {
        if (_toDelete != tile.Formation)
        {
            (Renamed, _toDelete, NewName, Message) = (null, tile.Formation, "", Tr.F($"Click the cross again to delete {tile.Name}."));
            return;
        }
        if (Try(() => OwnFormations.Delete(tile.Name))) Finish(null, Tr.F($"{tile.Name} has been deleted."));
    }

    [RelayCommand]
    private void Save()
    {
        string name = NewName.Trim();
        if (name == "") Message = Tr.T("Enter a name first.");
        else if (name.Length > MaxNameLength) Message = Tr.F($"At most {MaxNameLength} letters.");
        else if (lineup.AvailableFormations.Concat(lineup.SavedFormations).Any(f => f != Renamed && f.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
            Message = Tr.T("There is already a formation with this name.");
        else if (Renamed is { } renamed)
        {
            bool isSelected = lineup.SelectedFormation == renamed;
            if (Try(() => { if (name != renamed.Name) OwnFormations.Rename(renamed.Name, name); }))
                Finish(isSelected ? name : null, Tr.F($"The formation is now called {name}."));
        }
        else if (lineup.PitchSlots.Count != 11 || lineup.PitchSlots.Count(s => s.Zone == TacticalZone.Goalkeeper) != 1)
            Message = Tr.T("Exactly one player has to be in goal.");
        else if (Try(() => OwnFormations.Save(name, lineup.PitchSlots.Select(s => new FormationSlot { Zone = s.Zone, Position = s.Position }))))
            Finish(name, Tr.F($"{name} has been saved."));
    }

    private void Finish(string? selected, string message)
    {
        lineup.ReloadSavedFormations(selected);
        (Renamed, _toDelete, NewName, Message) = (null, null, "", message);
        Refresh();
    }

    private bool Try(Action change)
    {
        try
        {
            change();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = ex.Message;
            return false;
        }
    }
}
