using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.ViewModels;

/// <summary>One possible answer of the manager.</summary>
public record SubstitutionChoice(string Text, IRelayCommand Command);

/// <summary>After the match: a good player wants to know why he was substituted.</summary>
public partial class SubstitutionTalkViewModel : ViewModelBase
{
    private readonly SubstitutionTalk _talk;

    public string Title => Tr.F($"{_talk.Player.ShortName} wants to talk to you");
    public string Facts => Tr.F($"Note {MatchNoteText.Get(_talk.Note)}, substituted after {_talk.Minute} minutes");
    public string Question => _talk.Question;
    public List<SubstitutionChoice> Choices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(IsAnswered))]
    private string _reply = "";
    [ObservableProperty] private string _effect = "";
    public bool IsOpen => Reply == "";
    public bool IsAnswered => !IsOpen;

    public SubstitutionTalkViewModel(SubstitutionTalk talk)
    {
        _talk = talk;
        Choices = Enum.GetValues<SubstitutionAnswer>()
            .Select(a => new SubstitutionChoice(SubstitutionTalk.GetText(a), new RelayCommand(() => Answer(a)))).ToList();
    }

    private void Answer(SubstitutionAnswer answer)
    {
        if (IsAnswered) return;
        var result = _talk.Answer(answer);
        Effect = result.Effect;
        Reply = result.Text;
    }

    [RelayCommand]
    private void Close() => WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
}
