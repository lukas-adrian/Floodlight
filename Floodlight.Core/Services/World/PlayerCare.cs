using Floodlight.Core.Models;
using Floodlight.Core.Resources;

namespace Floodlight.Core.Services.World;

public enum PlayerCareKind
{
    Praise,
    Encourage,
    Listen,
    Criticise,
    Bonus,
    Fine,
    Captain,
    Appeal,
    // Asked why he was taken off, see SubstitutionTalk
    Substitution
}

public record PastCare(DateTime Date, int PlayerId, PlayerCareKind Kind);

/// <summary>What the player answers and what has changed.</summary>
public record CareResult(string Text, string Effect);

/// <summary>Talks, bonuses and fines for a single player and the choice of the captain.</summary>
public class PlayerCare
{
    public const int DaysBetweenTalks = 14;
    public const int DaysBetweenFines = 30;
    private const int BonusMemoryDays = 90;
    private const int CaptainMemoryDays = 60;
    private const int OffendedDays = 14;
    // Below this the player does not make an effort. 70 is normal
    private const double LowMotivation = 50;

    // Share of the yearly wage
    private static readonly (double Share, double Motivation)[] BonusLevels = [(0.005, 5), (0.01, 9), (0.02, 14)];
    private static readonly double[] FineLevels = [0.005, 0.01, 0.02];

    private readonly Team _team;
    private readonly TransferState _state;
    private readonly WorldSeason _season;
    private readonly Random _random;

    public PlayerCare(Team team, TransferState state, WorldSeason season, Random random)
    {
        _team = team;
        _state = state;
        _season = season;
        _random = random;
    }

    private static bool Is(Player player, PlayerCharacter character) => player.Character1 == character || player.Character2 == character;

    private int CountDays(Player player, DateTime today, int days, params PlayerCareKind[] kinds) =>
        _state.PlayerCare.Count(c => c.PlayerId == player.Id && kinds.Contains(c.Kind) && (today - c.Date).TotalDays < days);

    private void Remember(Player player, PlayerCareKind kind, DateTime today)
    {
        _state.PlayerCare.RemoveAll(c => (today - c.Date).TotalDays > BonusMemoryDays);
        _state.PlayerCare.Add(new PastCare(today.Date, player.Id, kind));
    }

    /// <summary>Changes the motivation and returns what is really left of it.</summary>
    private static double Change(Player player, double points)
    {
        double before = player.Motivation;
        player.Motivation = Math.Clamp(before + points, 0, 100);
        return player.Motivation - before;
    }

    private void ChangeOthers(Player player, double points, List<string> effects)
    {
        foreach (var other in _team.Players.Where(p => p != player)) Change(other, points);
        effects.Add(Tr.F($"Motivation of the team {points:+0.#;-0.#}"));
    }

    private static string Show(Player player, double points) => Tr.F($"Motivation of {player.ShortName} {points:+0.#;-0.#;0}");

    /// <summary>An offended player does not negotiate for a while.</summary>
    private void Offend(Player player, DateTime today, List<string> effects)
    {
        if (_random.NextDouble() >= HumorService.GetTouchiness(player)) return;
        var until = today.AddDays(OffendedDays);
        if (!_state.Blocked.TryGetValue(player.Id, out var old) || old < until) _state.Blocked[player.Id] = until;
        effects.Add(Tr.F($"does not negotiate for {OffendedDays} days"));
    }

    // --- Talk ---

    public bool CanTalk(Player player, DateTime today) => player.TeamId == _team.Id && CountDays(player, today, DaysBetweenTalks,
        PlayerCareKind.Praise, PlayerCareKind.Encourage, PlayerCareKind.Listen, PlayerCareKind.Criticise) == 0;

    /// <summary>1 = exactly what he needed, -1 = completely wrong.</summary>
    public static double GetFit(PlayerCareKind kind, Player player)
    {
        double form = (player.Form - 10) / 5, mood = (player.Motivation - PlayerFitness.NeutralMotivation) / 20;
        bool isSoft = HumorService.IsTouchy(player) || Is(player, PlayerCharacter.BundleOfNerves);
        double fit = kind switch
        {
            // Praise without a reason is flattery
            PlayerCareKind.Praise    => 0.1 + form + (Is(player, PlayerCharacter.StarAttitude) || Is(player, PlayerCharacter.TeenStar) ? 0.4 : 0),
            PlayerCareKind.Encourage => 0.1 - form + (isSoft ? 0.2 : 0),
            PlayerCareKind.Listen    => 0.1 - mood + (isSoft ? 0.3 : 0),
            // Somebody has to say it, but not to everybody
            _                        => -0.2 - Math.Min(form, mood) + (isSoft ? -0.8 : 0)
                                        + (Is(player, PlayerCharacter.Phlegmatic) || Is(player, PlayerCharacter.ModelProfessional) ? 0.4 : 0)
        };
        return Math.Clamp(fit, -1, 1);
    }

    public CareResult? Talk(Player player, PlayerCareKind kind, DateTime today)
    {
        if (!CanTalk(player, today)) return null;
        double fit = Math.Clamp(GetFit(kind, player) + (_random.NextDouble() - 0.5) * 0.4, -1, 1);
        Remember(player, kind, today);

        var effects = new List<string> { Show(player, Change(player, fit * (fit > 0 ? 12 : 8))) };
        if (kind == PlayerCareKind.Criticise && fit < -0.5) Offend(player, today, effects);
        string text = fit switch
        {
            > 0.5  => Tr.F($"{player.ShortName} leaves your office with a smile. \"Thanks, boss!\""),
            > 0.1  => Tr.F($"{player.ShortName} nods. \"I have understood.\""),
            > -0.3 => Tr.F($"{player.ShortName} shrugs. \"If you say so.\""),
            _      => Tr.F($"{player.ShortName} slams the door. That was not what he wanted to hear.")
        };
        return new CareResult(text, string.Join(", ", effects));
    }

    // --- Money ---

    public static List<long> GetBonuses(Player player) => BonusLevels.Select(l => GetAmount(player, l.Share)).ToList();
    public static List<long> GetFines(Player player) => FineLevels.Select(share => GetAmount(player, share)).ToList();
    private static long GetAmount(Player player, double share) => Math.Max(50, PlayerMarket.Round(player.WageEur * share));

    /// <summary>Bonus for a single player. Every further one within three months does less.</summary>
    public CareResult GiveBonus(Player player, int level, DateTime today)
    {
        int used = CountDays(player, today, BonusMemoryDays, PlayerCareKind.Bonus);
        long amount = GetBonuses(player)[level];
        Remember(player, PlayerCareKind.Bonus, today);
        _season.Finances.Book(_team, FinanceCategory.Bonuses, -amount);

        double greed = Is(player, PlayerCharacter.MoneyGrubber) ? 1.5
            : Is(player, PlayerCharacter.ModelProfessional) || Is(player, PlayerCharacter.ClubFan) ? 0.7 : 1.0;
        var effects = new List<string> { Show(player, Change(player, BonusLevels[level].Motivation * greed * Math.Pow(0.6, used))) };

        // A big one does not stay secret
        if (level == BonusLevels.Length - 1 || used > 0)
        {
            var envious = _team.Players.Where(p => p != player && (HumorService.IsTouchy(p) || Is(p, PlayerCharacter.MoneyGrubber))).ToList();
            foreach (var other in envious) Change(other, -4);
            if (envious.Count > 0) effects.Add(Tr.F($"Jealous team-mates: {envious.Count} (motivation -4)"));
        }
        effects.Add(Tr.F($"{-amount:+#,0;-#,0} euros"));
        return new CareResult(used > 1 ? Tr.F($"{player.ShortName} takes the envelope without looking up. He is used to it.")
            : Tr.F($"{player.ShortName} counts twice and says thank you."), string.Join(", ", effects));
    }

    public bool CanFine(Player player, DateTime today) => player.TeamId == _team.Id && CountDays(player, today, DaysBetweenFines, PlayerCareKind.Fine) == 0;

    /// <summary>Why a fine is fair, null if there is no reason.</summary>
    public static string? GetFineReason(Player player) =>
        player.Bans.Any(b => b.Matches > 0) ? Tr.T("banned after a card")
        : player.Motivation < LowMotivation ? Tr.T("no effort") : null;

    public CareResult? Fine(Player player, int level, DateTime today)
    {
        if (!CanFine(player, today)) return null;
        bool isFair = GetFineReason(player) != null, isTouchy = HumorService.IsTouchy(player);
        long amount = GetFines(player)[level];
        Remember(player, PlayerCareKind.Fine, today);
        _season.Finances.Book(_team, FinanceCategory.Events, amount);

        // A fair small fine wakes him up, a hard one only hurts
        double points = isFair ? isTouchy ? -6 - level * 4 : 5 - level * 5 : -10 - level * 6;
        var effects = new List<string> { Show(player, Change(player, points)) };
        ChangeOthers(player, isFair ? 1 : -2, effects);
        if (!isFair || isTouchy && level > 0) Offend(player, today, effects);
        effects.Add(Tr.F($"{amount:+#,0;-#,0} euros"));

        string text = !isFair ? Tr.F($"{player.ShortName} does not know what he is paying for. Neither does the team.")
            : points > 0 ? Tr.F($"{player.ShortName} pays and promises to do better.")
            : Tr.F($"{player.ShortName} pays and says nothing. The team finds it right.");
        return new CareResult(text, string.Join(", ", effects));
    }

    // --- Appeal ---

    private const int AppealMemoryDays = 21;
    // A ban for one match is not worth the paper
    private const int MinAppealBan = 2;
    private const double AppealWon = 0.35, AppealLost = 0.1;
    private const double AppealCost = 0.004;

    public PlayerBan? GetLongestBan(Player player) => player.Bans.Where(b => !_season.IsServed(player, b)).MaxBy(b => b.Matches);

    public static long GetAppealCost(Player player) => GetAmount(player, AppealCost);

    /// <summary>Only once for a ban.</summary>
    public bool CanAppeal(Player player, DateTime today) => player.TeamId == _team.Id && GetLongestBan(player)?.Matches >= MinAppealBan
        && CountDays(player, today, AppealMemoryDays, PlayerCareKind.Appeal) == 0;

    /// <summary>Mostly in vain. The court can also find that the ban was too short.</summary>
    public CareResult? Appeal(Player player, DateTime today)
    {
        if (!CanAppeal(player, today)) return null;
        var ban = GetLongestBan(player)!;
        long cost = GetAppealCost(player);
        Remember(player, PlayerCareKind.Appeal, today);
        _season.Finances.Book(_team, FinanceCategory.Fines, -cost);

        double luck = _random.NextDouble();
        int change = luck < AppealWon ? -1 : luck > 1 - AppealLost ? 1 : 0;
        ban.Matches += change;
        string text = change switch
        {
            < 0 => Tr.F($"The court agrees with the club. {player.ShortName} may play one match earlier."),
            > 0 => Tr.F($"The court has looked at the pictures again. {player.ShortName} has to miss one more match."),
            _   => Tr.F($"The appeal is rejected. The ban of {player.ShortName} stays as it is.")
        };
        return new CareResult(text, Tr.F($"Still banned: {ban.Matches}, {-cost:+#,0;-#,0} euros"));
    }

    // --- Captain ---

    /// <summary>The captain, a new one is found without trouble if there is none or if he has left.</summary>
    public Player? GetCaptain(DateTime today)
    {
        var captain = RolePicker.Pick(TeamRole.Captain, _state.Roles.CaptainId, _team.Players, today);
        _state.Roles.CaptainId = captain?.Id;
        return captain;
    }

    /// <summary>The old captain is hurt, the new one proud. The team asks itself whether the new one is better.</summary>
    public CareResult? ChangeCaptain(Player player, DateTime today)
    {
        var old = GetCaptain(today);
        if (old == player || player.TeamId != _team.Id) return null;
        int changes = _state.PlayerCare.Count(c => c.Kind == PlayerCareKind.Captain && (today - c.Date).TotalDays < CaptainMemoryDays);
        _state.Roles.CaptainId = player.Id;
        Remember(player, PlayerCareKind.Captain, today);

        var effects = new List<string> { Show(player, Change(player, changes > 0 ? 5 : 10)) };
        if (old != null)
        {
            bool isEasygoing = Is(old, PlayerCharacter.Cheerful) || Is(old, PlayerCharacter.Phlegmatic) || Is(old, PlayerCharacter.ModelProfessional);
            effects.Add(Show(old, Change(old, HumorService.IsTouchy(old) ? -25 : isEasygoing ? -5 : -14)));
            Offend(old, today, effects);
        }

        double difference = RolePicker.GetLeadership(player, today) - (old == null ? 0 : RolePicker.GetLeadership(old, today));
        double team = (difference > 0.005 ? 3 : difference < -0.005 ? -4 : 0) - (changes > 0 ? 3 : 0);
        if (team != 0) ChangeOthers(player, team, effects);

        string text = changes > 0 ? Tr.F($"{player.ShortName} is captain now. The team asks who it will be next week.")
            : difference > 0.005 ? Tr.F($"{player.ShortName} is captain now. The team applauds.")
            : difference < -0.005 ? Tr.F($"{player.ShortName} is captain now. The team is surprised, very surprised.")
            : Tr.F($"{player.ShortName} is captain now.");
        return new CareResult(text, string.Join(", ", effects));
    }
}
