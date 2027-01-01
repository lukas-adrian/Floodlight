using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Floodlight.Core.Models;
using Floodlight.Core.Resources;
using Floodlight.Core.Services;
using Floodlight.Core.Services.World;

namespace Floodlight.Services;

/// <summary>
/// Central service for the calendar event system.
/// Responsibilities:
///   1. Load event definitions and training locations from JSON
///   2. Validate and schedule events onto GameWorld.ScheduledEvents
///   3. Query active events for a given date
///   4. Apply daily effects per player during SimulateWeek
///   5. Resolve event results when an event ends
/// </summary>
public class CalendarEventService
{
    private readonly GameWorld _gameWorld;
    // Club that plans the events
    private readonly Team? _team;
    private readonly WorldSeason? _world;

    private IEnumerable<Player> Players => _team?.Players ?? _gameWorld.Players.Values.AsEnumerable();

    // Loaded definitions — keyed by Id for fast lookup
    public Dictionary<string, CalendarEventDefinition> Definitions { get; private set; } = new();
    public List<TrainingLocation> Locations { get; private set; } = new();
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public CalendarEventService(GameWorld gameWorld, Team? team = null, WorldSeason? world = null)
    {
        _gameWorld = gameWorld;
        _team = team;
        _world = world;
    }

    /// <summary>Price for the club of the player.</summary>
    public long GetCost(CalendarEventDefinition def, TrainingLocation? location, int days)
    {
        double size = _team == null ? 1.0 : PlayerMarket.GetSize(_team);
        return PlayerMarket.Round(def.Cost * (location?.CostMultiplier ?? 1.0) * days * size);
    }

    public bool CanPay(long cost) => cost <= 0 || _team == null || _team.TransferBudgetEur >= cost;
    
    public bool HasConflict(DateTime start, DateTime end, CalendarEventInstance? except = null)
    {
        return _gameWorld.ScheduledEvents.Any(e => e != except && e.OverlapsWith(start, end));
    }

    /// <summary>Moves an event that has not started. The price stays the same.</summary>
    public void Move(CalendarEventInstance instance, DateTime start)
    {
        int days = instance.DurationDays;
        instance.StartDate = start.Date;
        instance.EndDate = start.Date.AddDays(days - 1);
    }

    public bool IsOnMatchDay(DateTime start, DateTime end)
    {
        var current = start;
        while (current <= end)
        {
            var hasMatch = _gameWorld.ScheduledEvents.Any(e =>
            {
                if (!e.IsActiveOn(current)) return false;
                if (!Definitions.TryGetValue(e.DefinitionId, out var def)) return false;
                return def.Category == EventCategory.Match;
            });
            if (hasMatch) return true;
            current = current.AddDays(1);
        }
        return false;
    }

    // Plays a friendly and returns the result as text. True = at the opponent
    public Func<Team, bool, string>? PlayFriendly { get; set; }

    /// <summary>Friends of the own club stand first.</summary>
    public bool IsFriend(Team club) => _team != null && _gameWorld.Ties.Get(_team, club)?.Kind == TieKind.Friend;

    // Clubs that offer a friendly on one day
    private const int MinOffers = 3;
    private const int MaxOffers = 5;
    // Before the season and in the winter break
    private const int BreakOffers = 8;
    // Days without a league match that count as a break
    private const int BreakDays = 14;
    private const double ForeignShare = 0.3;
    // Nobody plays the same club again so soon
    private const int SameOpponentDays = 60;

    /// <summary>True if the club has no match in these days, nor on the day before or after.</summary>
    public bool IsFree(Team club, DateTime start, DateTime end)
    {
        bool IsIn(DateTime date) => date.Date >= start.Date.AddDays(-1) && date.Date <= end.Date.AddDays(1);
        return _world == null || club.League == null || !_world.Get(club.League).Dates.Any(IsIn) && !_world.GetCupFixtures(club).Any(f => IsIn(f.Date));
    }

    private bool IsBreak(DateTime day)
    {
        if (_world == null || _team?.League == null) return true;
        var dates = _world.Get(_team.League).Dates;
        var before = dates.Where(d => d.Date <= day.Date).DefaultIfEmpty(DateTime.MinValue).Max();
        var after = dates.Where(d => d.Date >= day.Date).DefaultIfEmpty(DateTime.MaxValue).Min();
        return (after - before).TotalDays > BreakDays;
    }

    /// <summary>Number from 0 to 1, always the same for a club and a day. Opening the window again brings no other clubs.</summary>
    private double GetChance(int id, DateTime day, int salt)
    {
        ulong x = (ulong)(uint)id * 0x9E3779B97F4A7C15UL ^ (ulong)(day.Date.Ticks / TimeSpan.TicksPerDay) * 0xBF58476D1CE4E5B9UL ^ (ulong)(uint)((_team?.Id ?? 0) * 31 + salt);
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return ((x ^ (x >> 31)) >> 11) / (double)(1UL << 53);
    }

    /// <summary>How much a club wants to play. Much better clubs rarely do, weaker ones like to come, rivals never.</summary>
    private double GetInterest(Team club)
    {
        if (_team == null) return 1;
        // Nobody crosses the ocean for a friendly
        if (club.League?.Country?.Code == "BR" != (_team.League?.Country?.Code == "BR")) return 0;
        var tie = _gameWorld.Ties.Get(_team, club)?.Kind;
        if (tie is TieKind.Rival or TieKind.Derby) return 0;
        double difference = PlayerMarket.GetStrength(club) - PlayerMarket.GetStrength(_team);
        return Math.Exp(-difference * difference / (difference > 0 ? 3 : 18)) * (tie == TieKind.Friend ? 6 : 1);
    }

    /// <summary>The few clubs that want a friendly in these days, friends and strong ones first. The place belongs to the offer.</summary>
    public List<(Team Team, bool IsAway)> GetOffers(DateTime start, DateTime end, int needed)
    {
        // Two clubs at least to choose from for a tournament
        int count = IsBreak(start) ? BreakOffers : Math.Max(needed == 1 ? 0 : needed + 2, MinOffers + (int)(GetChance(0, start, 1) * (MaxOffers - MinOffers + 1)));
        var recent = _gameWorld.ScheduledEvents.Where(e => Math.Abs((e.StartDate - start).TotalDays) < SameOpponentDays).SelectMany(e => e.OpponentTeamIds).ToHashSet();
        var clubs = _gameWorld.Leagues.Values.SelectMany(l => l.Teams)
            .Where(t => t.Id != _team?.Id && t.FirstTeamId != _team?.Id && _team?.FirstTeamId != t.Id && t.Players.Count > 0 && !recent.Contains(t.Id) && IsFree(t, start, end))
            .Select(t => (Team: t, Interest: GetInterest(t))).Where(t => t.Interest > 0.001)
            // Weighted draw without repeats
            .OrderByDescending(t => Math.Log(Math.Max(1e-12, GetChance(t.Team.Id, start, 2))) / t.Interest).Select(t => t.Team).ToList();
        var foreign = clubs.Where(t => t.League?.CountryId != _team?.League?.CountryId).ToList();
        var chosen = clubs.Except(foreign).Take(count - Math.Min(foreign.Count, (int)Math.Round(count * ForeignShare))).ToList();
        chosen.AddRange(foreign.Take(count - chosen.Count));
        return chosen.OrderByDescending(IsFriend).ThenByDescending(PlayerMarket.GetStrength).Select(t => (t, GetChance(t.Id, start, 3) < 0.5)).ToList();
    }

    public List<Team> GetOpponents(CalendarEventInstance instance) =>
        instance.OpponentTeamIds.Where(_gameWorld.Teams.ContainsKey).Select(id => _gameWorld.Teams[id]).ToList();

    public CalendarEventInstance ScheduleEvent(CalendarEventDefinition def, DateTime start, DateTime end, TrainingLocation? location = null,
        IEnumerable<Team>? opponents = null, bool isAway = false)
    {
        var instance = new CalendarEventInstance
        {
            DefinitionId = def.Id,
            StartDate = start,
            EndDate = end,
            IsResolved = false,
            LocationId = location?.Id,
            OpponentTeamIds = opponents?.Select(t => t.Id).ToList() ?? [],
            IsAway = isAway
        };
        instance.Cost = GetCost(def, location, instance.DurationDays);
        Pay(instance.Cost);
        _gameWorld.ScheduledEvents.Add(instance);
        return instance;
    }

    public IEnumerable<CalendarEventDefinition> GetAvailableDefinitions(GameWorld gameWorld)
    {
        return Definitions.Values.Where(def =>
            CalendarEventPrerequisiteResolver.IsMet(def.Prerequisite, gameWorld) && !IsUsedUp(def));
    }

    private bool IsUsedUp(CalendarEventDefinition def) => def.IsOncePerSeason && _gameWorld.ScheduledEvents.Any(e => e.DefinitionId == def.Id);

    public static bool IsInMonth(CalendarEventDefinition def, DateTime date) => def.Months.Count == 0 || def.Months.Contains(date.Month);

    /// <summary>How much of the good mood of the last parties is still there after the holidays.</summary>
    private const double SpiritShare = 0.4;
    private const double MaxSpirit = 8;

    /// <summary>Motivation for the next season from the celebrations after the last match.</summary>
    public double GetSpirit(DateTime lastMatch) => Math.Min(MaxSpirit, SpiritShare * _gameWorld.ScheduledEvents
        .Where(e => e.IsResolved && e.StartDate.Date > lastMatch.Date && Definitions.ContainsKey(e.DefinitionId))
        .Sum(e => Definitions[e.DefinitionId].DailyEffects.Where(f => f.Field == "Motivation").Sum(f => f.Delta) * e.DurationDays));

    // -------------------------------------------------------------------------
    // 1. LOADING
    // -------------------------------------------------------------------------

    /// <summary>Loads events.json and training_locations.json from PathService paths.</summary>
    public void LoadAll()
    {
        LoadDefinitions(PathService.EventsFilePath);
        LoadLocations(PathService.TrainingLocationsFilePath);
    }

    public void LoadDefinitions(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"events.json not found at: {filePath}");

        var json = File.ReadAllText(filePath);
        var list = JsonSerializer.Deserialize<List<CalendarEventDefinition>>(json, JsonOptions)
                   ?? throw new InvalidOperationException("Failed to deserialize events.json");

        Definitions = list.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
    }

    public void LoadLocations(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"training_locations.json not found at: {filePath}");

        var json = File.ReadAllText(filePath);
        Locations = JsonSerializer.Deserialize<List<TrainingLocation>>(json, JsonOptions)
                    ?? throw new InvalidOperationException("Failed to deserialize training_locations.json");
    }

    // -------------------------------------------------------------------------
    // 2. SCHEDULING
    // -------------------------------------------------------------------------

    /// <summary>
    /// Validates and schedules a new event instance.
    /// Returns a ScheduleResult describing success or the reason for failure.
    /// </summary>
    public ScheduleResult TrySchedule(CalendarEventInstance instance)
    {
        if (!Definitions.TryGetValue(instance.DefinitionId, out var def))
            return ScheduleResult.Fail("Unknown event definition: " + instance.DefinitionId);

        // Prerequisite check
        if (!CalendarEventPrerequisiteResolver.IsMet(def.Prerequisite, _gameWorld))
            return ScheduleResult.Fail("Prerequisite not met: " + def.Prerequisite);

        // Duration range check
        if (instance.DurationDays < def.MinDays || instance.DurationDays > def.MaxDays)
            return ScheduleResult.Fail($"Duration {instance.DurationDays} outside allowed range [{def.MinDays}–{def.MaxDays}]");

        // No overlap with existing events
        foreach (var existing in _gameWorld.ScheduledEvents)
        {
            if (instance.OverlapsWith(existing))
                return ScheduleResult.Fail("Event overlaps with an existing scheduled event.");
        }

        // No event on a matchday
        if (IsOnMatchDay(instance.StartDate, instance.EndDate))
            return ScheduleResult.Fail("Event cannot be scheduled on a matchday.");

        _gameWorld.ScheduledEvents.Add(instance);
        return ScheduleResult.Ok();
    }

    /// <summary>Removes a scheduled event instance by its InstanceId.</summary>
    public bool Cancel(string instanceId)
    {
        var instance = _gameWorld.ScheduledEvents.FirstOrDefault(e => e.InstanceId == instanceId);
        if (instance == null) return false;
        _gameWorld.ScheduledEvents.Remove(instance);
        // Only events that have not started can be deleted
        Pay(-instance.Cost);
        return true;
    }

    private void Pay(long cost)
    {
        if (cost != 0 && _team != null) _world?.Finances.Book(_team, FinanceCategory.Events, -cost);
    }

    // -------------------------------------------------------------------------
    // 3. QUERYING
    // -------------------------------------------------------------------------

    /// <summary>Returns all event instances active on the given date.</summary>
    public List<CalendarEventInstance> GetActiveOn(DateTime date)
        => _gameWorld.ScheduledEvents.Where(e => e.IsActiveOn(date)).ToList();

    /// <summary>
    /// Returns all event definitions available to the player right now
    /// (prerequisites met, loaded correctly).
    /// </summary>
    public List<CalendarEventDefinition> GetAvailableDefinitions()
        => Definitions.Values
            .Where(d => CalendarEventPrerequisiteResolver.IsMet(d.Prerequisite, _gameWorld))
            .OrderBy(d => d.Category)
            .ThenBy(d => d.Id)
            .ToList();

    /// <summary>Returns a TrainingLocation by id, or null if not found.</summary>
    public TrainingLocation? GetLocation(string locationId)
        => Locations.FirstOrDefault(l => l.Id.Equals(locationId, StringComparison.OrdinalIgnoreCase));

    // -------------------------------------------------------------------------
    // 4. DAILY EFFECTS (called from SimulateWeek each day)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Applies all active event daily effects to every player of the own team on the given date.
    /// Call this once per simulated day, after SimulateDay() and before ApplyDailyRecovery().
    /// Returns the list of active instances that were processed (for logging/UI).
    /// </summary>
    public List<CalendarEventInstance> ApplyDailyEffects(DateTime date)
    {
        var activeInstances = GetActiveOn(date);

        foreach (var instance in activeInstances)
        {
            if (!Definitions.TryGetValue(instance.DefinitionId, out var def))
                continue;

            // Get location multiplier if applicable
            float effectMultiplier = 1.0f;
            var effects = def.DailyEffects;
            if (!string.IsNullOrEmpty(instance.LocationId))
            {
                var location = GetLocation(instance.LocationId);
                if (location?.EffectMultiplier.HasValue == true)
                    effectMultiplier = location.EffectMultiplier.Value;
                if (location?.DailyEffects.Count > 0) effects = location.DailyEffects;
            }

            // Apply each daily effect to every player
            foreach (var player in Players)
            {
                foreach (var effect in effects)
                {
                    ApplyEffectToPlayer(player, effect.Field, effect.Delta * effectMultiplier);
                }
            }
        }

        return activeInstances;
    }

    // -------------------------------------------------------------------------
    // 5. RESULT RESOLUTION (called when event ends)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Resolves the result of a completed event.
    /// - Picks the correct result entry from the escalating pool
    /// - Applies bonus effects to all players
    /// - Increments SeasonEventLog
    /// - Marks instance as resolved
    /// Returns the fired EventResultEntry for display on the result screen.
    /// Returns null if already resolved or definition not found.
    /// </summary>
    public EventResultEntry? ResolveResult(CalendarEventInstance instance)
    {
        if (instance.IsResolved) return null;
        if (!Definitions.TryGetValue(instance.DefinitionId, out var def)) return null;
        if (def.Results.Count == 0) return null;

        var log = _gameWorld.EventLog;
        int resultIndex = log.GetResultIndex(def.ResultGroupId, def.Results.Count);
        var result = def.Results[resultIndex];

        // Apply bonus effects to all players
        foreach (var player in Players)
        {
            foreach (var effect in result.BonusEffects)
            {
                ApplyEffectToPlayer(player, effect.Field, effect.Delta);
            }
        }

        // Increment usage count
        log.Increment(def.ResultGroupId);

        // Mark resolved
        instance.IsResolved = true;
        instance.FiredResultIndex = resultIndex;

        return result;
    }

    /// <summary>Looks for a talent for the youth team, returns his name.</summary>
    public Func<DateTime, string?>? FindTalent { get; set; }

    /// <summary>Resolves an event that ends today and tells what happened.</summary>
    public HumorNews? Finish(CalendarEventInstance instance, DateTime today, Random random)
    {
        if (ResolveResult(instance) is not { } result || !Definitions.TryGetValue(instance.DefinitionId, out var def)) return null;

        // The daily effects of a training camp are shown in the week
        var effects = def.MaxDays == 1 ? def.DailyEffects.Concat(result.BonusEffects).ToList() : result.BonusEffects.ToList();
        double fans = result.FanHappinessDelta;
        string text = result.GetText();
        if (PlayFriendly != null && GetOpponents(instance) is { Count: > 0 } opponents)
            text = string.Join("\n", opponents.Select(t => PlayFriendly(t, instance.IsAway))) + "\n" + text;

        if (result.Extra is { } extra && random.NextDouble() < extra.Chance)
        {
            string? talent = extra.FindsTalent ? FindTalent?.Invoke(today) : null;
            if (!extra.FindsTalent || talent != null)
            {
                text += "\n" + extra.GetText().Replace("{player}", talent);
                fans += extra.FanHappinessDelta;
                effects.AddRange(extra.BonusEffects);
                foreach (var player in Players)
                    foreach (var effect in extra.BonusEffects) ApplyEffectToPlayer(player, effect.Field, effect.Delta);
            }
        }
        if (fans != 0) _world?.Finances.Stadium?.ChangeFanMood(fans);

        var texts = effects.GroupBy(e => e.Field).Select(g => (g.Key, Sum: g.Sum(e => e.Delta))).Where(e => e.Sum != 0)
            .Select(e => $"{Tr.T(e.Key)} {e.Sum:+0.#;-0.#}").ToList();
        if (fans != 0) texts.Add(Tr.F($"Fans {fans:+0.#;-0.#} %"));
        return new HumorNews(today, $"{def.GetName()}: {text}", string.Join(", ", texts));
    }

    // -------------------------------------------------------------------------
    // HELPERS
    // -------------------------------------------------------------------------

    /// <summary>
    /// Applies a delta to a named player property via reflection-free explicit mapping.
    /// Add new fields here as your Player model grows.
    /// </summary>
    /// <summary>
    /// Applies a delta to a named player property.
    /// Field names must match Player property names exactly.
    /// Player uses double, effects use float — cast is safe here.
    /// </summary>
    private static void ApplyEffectToPlayer(Player player, string field, float delta)
    {
        switch (field)
        {
            case "Condition":
                player.Condition = Clamp(player.Condition + delta, 0, 100);
                break;
            case "Freshness":
                player.Freshness = Clamp(player.Freshness + delta, 0, 100);
                break;
            case "Form":
                player.Form = Clamp(player.Form + delta, 0, PlayerFitness.MaxForm);
                break;
            case "Motivation":
                player.Motivation = Clamp(player.Motivation + delta, 0, 100);
                break;
            // Add more player fields here as needed:
            // case "MainSkill": player.MainSkill = Clamp(player.MainSkill + delta, 0, 100); break;
        }
    }

    private static double Clamp(double value, double min, double max)
        => value < min ? min : value > max ? max : value;
}

/// <summary>Result of a TrySchedule call.</summary>
public class ScheduleResult
{
    public bool Success { get; private set; }
    public string? ErrorMessage { get; private set; }

    private ScheduleResult() { }

    public static ScheduleResult Ok() => new() { Success = true };
    public static ScheduleResult Fail(string message) => new() { Success = false, ErrorMessage = message };
}