using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services.World;
using Floodlight.ViewModels;

namespace Floodlight.Editor.ViewModels;

public record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>A special skill: strong, weak or neither.</summary>
public record SkillRow(SkillType Type, int Level, string Text)
{
    public bool IsStrong => Level > 0;
    public bool IsWeak => Level < 0;
}

/// <summary>All values of one player. They go straight to the player, the database is written later.</summary>
public partial class PlayerEditViewModel : ViewModelBase
{
    private const string DateFormat = "dd.MM.yyyy";

    private readonly WorldEditor _editor;
    private readonly Action _onChanged;

    public Player Player { get; }

    public static List<Choice<Position>> Positions { get; } = PlayerGenerator.AllPositions.Append(Core.Models.Position.SW).Select(p => new Choice<Position>(p, $"{Tr.Short(p)}  {Tr.Name(p, "_Long")}")).ToList();
    public static List<Choice<StrongFoot>> Feet { get; } = GetChoices<StrongFoot>("_Long");
    public static List<Choice<PlayerProperty>> Properties { get; } = GetChoices<PlayerProperty>();
    public static List<Choice<PlayerCharacter>> Characters { get; } = GetChoices<PlayerCharacter>();
    public List<Country> Countries => _editor.Countries;

    private static List<Choice<T>> GetChoices<T>(string suffix = "") where T : struct, Enum =>
        Enum.GetValues<T>().Select(v => new Choice<T>(v, v.ToString() == "None" ? "-" : Tr.Name(v, suffix))).ToList();

    [ObservableProperty] private List<SkillRow> _skills = [];
    [ObservableProperty] private string _dateText;
    [ObservableProperty] private bool _isDateWrong;

    public PlayerEditViewModel(WorldEditor editor, Player player, Action onChanged)
    {
        _editor = editor;
        _onChanged = onChanged;
        Player = player;
        _dateText = player.DateOfBirth.ToString(DateFormat, CultureInfo.InvariantCulture);
        ShowSkills();
    }

    private void Changed(string? name = null)
    {
        if (name != null) OnPropertyChanged(name);
        _onChanged();
    }

    public string FullName
    {
        get => Player.FullName;
        set
        {
            // The database needs a name, the old one stays until there is a new one
            if (string.IsNullOrWhiteSpace(value) || value == Player.FullName) return;
            // The short name follows as long as it is the last name
            bool isLastName = Player.ShortName == GetLastName(Player.FullName);
            Player.FullName = value.Trim();
            if (isLastName) Player.ShortName = GetLastName(Player.FullName);
            OnPropertyChanged(nameof(ShortName));
            Changed();
        }
    }

    private static string GetLastName(string name) => name.Trim().Split(' ')[^1];

    public string ShortName
    {
        get => Player.ShortName;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == Player.ShortName) return;
            Player.ShortName = value.Trim();
            Changed();
        }
    }

    partial void OnDateTextChanged(string value)
    {
        IsDateWrong = !DateTime.TryParseExact(value.Trim(), ["d.M.yyyy", DateFormat], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date.Year < _editor.Start.Year - 80 || date.Year > _editor.Start.Year - 13;
        if (IsDateWrong || date == Player.DateOfBirth) return;
        Player.DateOfBirth = date;
        Changed();
    }

    public Choice<Position>? Position
    {
        get => Positions.FirstOrDefault(p => p.Value == Player.Position);
        set
        {
            if (value == null || value.Value == Player.Position) return;
            Player.Position = value.Value;
            ShowSkills();
            Changed();
        }
    }

    public decimal? Strength
    {
        get => (decimal)Player.MainSkill;
        set
        {
            if (value == null) return;
            Player.MainSkill = (double)Math.Round(value.Value, 1);
            Changed();
        }
    }

    public decimal? Talent
    {
        get => Player.Talent;
        set
        {
            if (value == null) return;
            Player.Talent = (int)value;
            Changed();
        }
    }

    public decimal? Number
    {
        get => Player.ClubJerseyNumber;
        set
        {
            if (value == null) return;
            Player.ClubJerseyNumber = (int)value;
            Changed();
        }
    }

    public Choice<StrongFoot>? Foot
    {
        get => Feet.FirstOrDefault(c => c.Value == Player.StrongFoot);
        set => Set(value, v => Player.StrongFoot = v);
    }

    public Choice<PlayerProperty>? Property1
    {
        get => Properties.FirstOrDefault(c => c.Value == Player.Property1);
        set => Set(value, v => Player.Property1 = v);
    }

    public Choice<PlayerProperty>? Property2
    {
        get => Properties.FirstOrDefault(c => c.Value == Player.Property2);
        set => Set(value, v => Player.Property2 = v);
    }

    public Choice<PlayerCharacter>? Character1
    {
        get => Characters.FirstOrDefault(c => c.Value == Player.Character1);
        set => Set(value, v => Player.Character1 = v);
    }

    public Choice<PlayerCharacter>? Character2
    {
        get => Characters.FirstOrDefault(c => c.Value == Player.Character2);
        set => Set(value, v => Player.Character2 = v);
    }

    // The boxes send null when they are cleared
    private void Set<T>(Choice<T>? choice, Action<T> set)
    {
        if (choice == null) return;
        set(choice.Value);
        Changed();
    }

    public Country? Country
    {
        get => Countries.FirstOrDefault(c => c.Id == Player.NationalityId);
        set
        {
            if (value == null || value.Id == Player.NationalityId) return;
            Player.NationalityId = value.Id;
            Changed();
        }
    }

    private void ShowSkills() => Skills = SkillCatalog.GetSkills(Player.Position)
        // Imported players also have others
        .Concat(Player.Skills.Select(s => s.Type)).Distinct()
        .Select(t => (Type: t, Level: Player.Skills.FirstOrDefault(s => s.Type == t)?.Level ?? 0))
        .Select(s => new SkillRow(s.Type, s.Level, (s.Level > 0 ? "+ " : s.Level < 0 ? "− " : "") + Tr.Name(s.Type))).ToList();

    /// <summary>Nothing, strong, weak and nothing again.</summary>
    [RelayCommand]
    private void SwitchSkill(SkillRow? row)
    {
        if (row == null) return;
        _editor.SetSkill(Player, row.Type, row.Level == 0 ? 1 : row.Level > 0 ? -1 : 0);
        ShowSkills();
        Changed();
    }
}
