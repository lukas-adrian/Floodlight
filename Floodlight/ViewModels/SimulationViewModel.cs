using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Floodlight.Core.Models;
using Floodlight.Core.Services;
using Floodlight.Core.Services.Simulation;
using System.Collections.ObjectModel;
using Floodlight.Core.Interfaces;
using Floodlight.Core.Services.LeagueRules;
using System.IO;
using System;

namespace Floodlight.ViewModels;

public partial class SimulationViewModel : ViewModelBase
{
    private readonly GameWorld _world;
    private readonly SeasonSimulator _seasonSimulator;
    private readonly WorldUpdater _worldUpdater;
    private readonly List<ILeagueRules> _ruleEngines;

    [ObservableProperty]
    private ViewModelBase _currentView;

    [ObservableProperty]
    private League _selectedLeague;

    public ObservableCollection<League> AllLeagues { get; } = new();

    public SimulationViewModel()
    {
        string solutionRoot = FindSolutionRoot();
        string configPath = Path.Combine(solutionRoot, "Floodlight.CLI", "Configs");
        
        _world = WorldGenerator.GenerateTestWorld();
        
        var engine = new SimpleMatchEngine();
        var configService = new ConfigService(configPath);
        _ruleEngines = new List<ILeagueRules> { new StandardLeagueRules() };
        
        _seasonSimulator = new SeasonSimulator(_world, engine, configService, _ruleEngines);
        _worldUpdater = new WorldUpdater(_world, _ruleEngines);

        foreach (var league in _world.Countries.SelectMany(c => c.Leagues))
        {
            AllLeagues.Add(league);
        }

        _selectedLeague = AllLeagues.First();
        OnSelectedLeagueChanged(_selectedLeague);
    }

    partial void OnSelectedLeagueChanged(League value)
    {
        if (value == null) return;
        CurrentView = new LeagueTableViewModel(value);
    }

    [RelayCommand]
    private void SimulateFullSeason()
    {
        _seasonSimulator.SimulateFullSeason();
        if (CurrentView is LeagueTableViewModel vm) vm.Update(SelectedLeague);
    }

    [RelayCommand]
    private void ProcessEndOfSeason()
    {
        _worldUpdater.ProcessEndOfSeason();
        _seasonSimulator.StartNewSeason();
        OnSelectedLeagueChanged(SelectedLeague);
    }

    private string FindSolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !dir.GetFiles("Floodlight.sln").Any())
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not find the solution root.");
    }
}
