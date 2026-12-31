using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using Floodlight.Core.Resources;
using Floodlight.Core.Models;
using Floodlight.Services;

namespace Floodlight.ViewModels;

public partial class CreateManagerViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _firstName = string.Empty;
    
    [ObservableProperty]
    private string _lastName = string.Empty;
    
    [ObservableProperty]
    private DateTimeOffset _birthDate = new DateTimeOffset(1990, 1, 1, 0, 0, 0, TimeSpan.Zero);
    
    [ObservableProperty]
    private string _nationality = string.Empty; // For now, text field, later dropdown
    
    [ObservableProperty]
    private bool _canContinue;
    
    private Manager _newManager = new Manager();
    
    public Action<string>? Navigate { get; set; }

    // Somebody is always chosen, whoever does not care gets a face as well
    public ManagerPictureViewModel Face { get; } = new(ManagerPictures.GetNames() is { Count: > 0 } names ? names[Random.Shared.Next(names.Count)] : null);

    // --- Skills ---

    public List<StartSkillRow> Skills { get; } = ManagerSkills.All.Select(s => new StartSkillRow(s)).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBeginner), nameof(IsExperienced), nameof(IsStar))]
    private ManagerStart _start = ManagerStart.Experienced;
    public bool IsBeginner => Start == ManagerStart.Beginner;
    public bool IsExperienced => Start == ManagerStart.Experienced;
    public bool IsStar => Start == ManagerStart.Star;

    [ObservableProperty] private string _pointsText = "";
    private int FreePoints => ManagerSkills.GetStartLevel(Start) * Skills.Count - Skills.Sum(s => s.Level);

    public CreateManagerViewModel() => ChooseStart(Start.ToString());

    /// <summary>All skills on the same level, points can be moved after that.</summary>
    [RelayCommand]
    private void ChooseStart(string start)
    {
        Start = Enum.Parse<ManagerStart>(start);
        foreach (var skill in Skills) skill.Level = ManagerSkills.GetStartLevel(Start);
        ShowPoints();
    }

    [RelayCommand]
    private void Lower(StartSkillRow row)
    {
        if (row.Level > 0) row.Level--;
        ShowPoints();
    }

    [RelayCommand]
    private void Raise(StartSkillRow row)
    {
        if (row.Level < ManagerSkills.MaxStartLevel && FreePoints > 0) row.Level++;
        ShowPoints();
    }

    private void ShowPoints() => PointsText = Tr.F($"Free points: {FreePoints}");

    public ManagerSkills GetSkills() => new() { Levels = Skills.ToDictionary(s => s.Skill, s => (double)s.Level) };

    partial void OnFirstNameChanged(string value)
    {
        _newManager.FirstName = value;
        UpdateCanContinue();
    }
    
    partial void OnLastNameChanged(string value)
    {
        _newManager.LastName = value;
        UpdateCanContinue();
    }
    
    partial void OnBirthDateChanged(DateTimeOffset value)
    {
        _newManager.BirthDate = value.DateTime;
        UpdateCanContinue();
    }
    
    partial void OnNationalityChanged(string value)
    {
        _newManager.Nationality = value;
        UpdateCanContinue();
    }
    
    private void UpdateCanContinue()
    {
        CanContinue = !string.IsNullOrWhiteSpace(FirstName) && !string.IsNullOrWhiteSpace(LastName);
    }
    
    [RelayCommand]
    private void Continue()
    {
        if (CanContinue)
        {
            Navigate?.Invoke($"TeamSelection:{_newManager.FirstName}|{_newManager.LastName}");
        }
    }
    
    [RelayCommand]
    private void GoBack()
    {
        Navigate?.Invoke("BackToMainMenu");
    }
}