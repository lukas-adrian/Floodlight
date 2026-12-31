using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;

namespace Floodlight.ViewModels;

/// <summary>Window with the captain and the takers of penalties, free kicks and corners.</summary>
public partial class TeamRolesViewModel(List<RoleRow> roles) : ViewModelBase
{
    [ObservableProperty] private List<RoleRow> _roles = roles;

    [RelayCommand]
    private void Close() => WeakReferenceMessenger.Default.Send(new ClosePlayerDetailMessage());
}
