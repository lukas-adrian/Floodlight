using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

public record ManagerSkillRow(ManagerSkill Skill, string Name, string Use, double Level, string LevelText, bool IsFocus, string Price, string CourseText)
{
    public bool CanLearn => CourseText == "";
    public bool HasCourseText => !CanLearn;
}

/// <summary>Skills of the manager with focus and courses.</summary>
public partial class ManagerSkillsViewModel(ManagerCareer career, GameWorld gameWorld) : ViewModelBase
{
    private DateTime Today => gameWorld.CurrentDate.Date;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private List<ManagerSkillRow> _rows = [];
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _moneyText = "";

    public static string GetName(ManagerSkill skill) => skill switch
    {
        ManagerSkill.Negotiation => Tr.T("Negotiating"), ManagerSkill.Motivation => Tr.T("Motivating"), ManagerSkill.Training => Tr.T("Training methods"),
        ManagerSkill.Authority => Tr.T("Authority"), ManagerSkill.Languages => Tr.T("Foreign languages"), ManagerSkill.Charisma => Tr.T("Charisma"),
        _ => Tr.T("Dealing with young players")
    };

    public static string GetUse(ManagerSkill skill) => skill switch
    {
        ManagerSkill.Negotiation => Tr.T("Clubs, players and presidents come closer to you."),
        ManagerSkill.Motivation  => Tr.T("Your words before the match have more effect."),
        ManagerSkill.Training    => Tr.T("The players learn skills faster."),
        ManagerSkill.Authority   => Tr.T("Fewer players break the house rules."),
        ManagerSkill.Languages   => Tr.T("Players from abroad are easier to convince."),
        ManagerSkill.Charisma    => Tr.T("Other clubs and your board like you more."),
        _                        => Tr.T("Players up to 21 in your team get better faster.")
    };

    [RelayCommand]
    private void Open()
    {
        (Message, IsOpen) = ("", true);
        Refresh();
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    public void Refresh()
    {
        if (!IsOpen) return;
        var skills = career.Skills;
        int season = PlayerMarket.GetSeasonEnd(Today) - 1;
        MoneyText = Tr.F($"Own money: {FinanceViewModel.FormatFull(career.Money)}");
        Rows = ManagerSkills.All.Select(s => new ManagerSkillRow(s, GetName(s), GetUse(s), skills.Get(s), $"{skills.GetLevel(s)} / {ManagerSkills.MaxLevel}", skills.Focus == s,
            FinanceViewModel.FormatFull(skills.GetCoursePrice(s)),
            skills.Course == s ? Tr.F($"Course until {skills.CourseUntil:dd.MM.yyyy}") : skills.GetLevel(s) >= ManagerSkills.MaxLevel ? Tr.T("Perfect")
                : skills.CourseSeason == season ? Tr.T("One course per season") : skills.GetCoursePrice(s) > career.Money ? Tr.T("Not enough money.") : "")).ToList();
    }

    [RelayCommand]
    private void SetFocus(ManagerSkillRow row)
    {
        career.Skills.Focus = row.IsFocus ? null : row.Skill;
        Refresh();
    }

    [RelayCommand]
    private void Learn(ManagerSkillRow row)
    {
        if (!row.CanLearn) return;
        career.Money -= career.Skills.GetCoursePrice(row.Skill);
        career.Skills.StartCourse(row.Skill, Today, PlayerMarket.GetSeasonEnd(Today) - 1);
        Message = Tr.F($"The course starts: {row.Name}. You have one level more in eight weeks.");
        Refresh();
    }
}

/// <summary>A skill while the manager is created.</summary>
public partial class StartSkillRow(ManagerSkill skill) : ObservableObject
{
    public ManagerSkill Skill => skill;
    public string Name => ManagerSkillsViewModel.GetName(skill);
    public string Use => ManagerSkillsViewModel.GetUse(skill);
    [ObservableProperty] private int _level;
}
