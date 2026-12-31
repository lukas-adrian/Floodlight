using Floodlight.Core.Models;

namespace Floodlight.Core.Services.World;

/// <summary>
/// Creates players and teams with random names. Used to fill the database and for young players
/// at the end of a season. The same seed gives the same result.
/// </summary>
public class PlayerGenerator
{
    private const double MinSkill = 1.0;
    private const double MaxGeneratedSkill = 11.0;

    // Young players start below the level of the team, on top of the malus for their age.
    // Weak players improve faster, so the gap is bigger for weak teams. Measured with the
    // season simulation: with these values the strength of the leagues stays the same
    private const double YouthGap = 1.57;
    private const double YouthGapPerLevel = 0.078;

    // Smallest usable squad per position, then the positions of the other places
    private static readonly (Position Position, int Count)[] MinimumPerPosition =
    [
        (Position.GK, 2), (Position.CB, 4), (Position.LB, 2), (Position.RB, 2), (Position.DM, 2),
        (Position.LM, 1), (Position.RM, 1), (Position.AM, 2), (Position.ST, 3)
    ];

    private static readonly Position[] ExtraPositions =
        [Position.CB, Position.DM, Position.ST, Position.LM, Position.RM, Position.AM];

    // The Anstoss data only knows midfielders on the wings, real wingers and central midfielders come with new players
    private const double WingerShare = 0.5;
    private const double CentralShare = 0.3;

    /// <summary>Positions that every squad needs. Wingers and central midfielders count for the position next to them.</summary>
    public static IEnumerable<Position> Positions => MinimumPerPosition.Select(m => m.Position);

    /// <summary>All positions a player can have, from the goal to the front.</summary>
    public static readonly Position[] AllPositions =
    [
        Position.GK, Position.CB, Position.LB, Position.RB, Position.DM, Position.CM, Position.LM, Position.RM,
        Position.AM, Position.LW, Position.RW, Position.ST
    ];

    /// <summary>The position of the squad planning: a left winger covers the left side of the midfield.</summary>
    public static Position GetGroup(Position position) => position switch
    {
        Position.LW => Position.LM,
        Position.RW => Position.RM,
        Position.CM => Position.DM,
        _           => position
    };

    /// <summary>Makes a winger or a central midfielder out of some of the midfielders.</summary>
    public Position Specialize(Position position) => position switch
    {
        Position.LM when _random.NextDouble() < WingerShare  => Position.LW,
        Position.RM when _random.NextDouble() < WingerShare  => Position.RW,
        Position.DM when _random.NextDouble() < CentralShare => Position.CM,
        _                                                    => position
    };

    private const string FallbackNames = "EN";

    private readonly Dictionary<string, NameList> _names;
    private readonly Random _random;

    public PlayerGenerator(Dictionary<string, NameList> names, Random random)
    {
        _names = names;
        _random = random;
    }

    /// <summary>Adds players until every position is covered and the squad has the wanted size.</summary>
    /// <returns>The new players.</returns>
    public List<Player> FillSquad(Team team, string countryCode, int? countryId, double teamSkill, DateTime today, int size)
    {
        var added = new List<Player>();

        void Add(Position position)
        {
            var player = CreatePlayer(countryCode, countryId, Specialize(position), teamSkill, _random.Next(18, 34), today);
            player.ClubJerseyNumber = GetFreeNumber(team);
            team.Players.Add(player);
            added.Add(player);
        }

        foreach (var (position, count) in MinimumPerPosition)
        {
            while (team.Players.Count(p => GetGroup(p.Position) == position) < count) Add(position);
        }

        while (team.Players.Count < size) Add(ExtraPositions[_random.Next(ExtraPositions.Length)]);
        return added;
    }

    /// <summary>A player from the youth team, on the position with the fewest players.</summary>
    public Player CreateYouthPlayer(Team team, string countryCode, int? countryId, double teamLevel, DateTime today)
    {
        // Compared to the minimum, so there are always more centre backs than goalkeepers
        var position = MinimumPerPosition
            .OrderBy(m => (team.Players.Count(p => GetGroup(p.Position) == m.Position) + _random.NextDouble()) / m.Count)
            .First().Position;
        var player = CreatePlayer(countryCode, countryId, Specialize(position), teamLevel - GetYouthGap(teamLevel), _random.Next(17, 20), today);
        player.ClubJerseyNumber = GetFreeNumber(team);
        return player;
    }

    /// <summary>A junior of the academy. teamLevel = level of the first team, a junior is still far away from it.</summary>
    public Player CreateJunior(string countryCode, int? countryId, Position position, double teamLevel, int age, DateTime today) =>
        CreatePlayer(countryCode, countryId, position, teamLevel - GetYouthGap(teamLevel), age, today);

    private static double GetYouthGap(double teamLevel) => YouthGap - teamLevel * YouthGapPerLevel;

    /// <summary>True if the squad would be too small on this position without the player.</summary>
    public static bool IsNeeded(Team team, Player player) =>
        team.Players.Count(p => GetGroup(p.Position) == GetGroup(player.Position))
        <= MinimumPerPosition.FirstOrDefault(m => m.Position == GetGroup(player.Position)).Count;

    // The best players of a team play in front, as in the imported data. Without that there are fewer goals every year
    private const double AttackBonus = 0.2;

    private static double GetPositionBonus(Position position) => position switch
    {
        Position.GK or Position.CB or Position.SW or Position.LB or Position.RB or Position.LWB or Position.RWB => -AttackBonus,
        Position.DM or Position.CM => 0,
        _ => AttackBonus
    };

    public Player CreatePlayer(string countryCode, int? countryId, Position position, double teamSkill, int age, DateTime today)
    {
        var names = GetNames(countryCode);
        string firstName = Pick(names.FirstNames);
        string lastName = Pick(names.LastNames);

        // Young players still have to develop, old ones are past their best
        double ageMalus = age < 22 ? (22 - age) * 0.35 : age > 32 ? (age - 32) * 0.3 : 0.0;
        double skill = teamSkill + NextGaussian() * 0.8 - ageMalus + GetPositionBonus(position);

        var player = new Player
        {
            ShortName        = lastName,
            FullName         = $"{firstName} {lastName}",
            NationalityId    = countryId,
            Position         = position,
            AssignedPosition = position,
            SidePosition     = SidePositionFlags.None,
            StrongFoot       = position is Position.LB or Position.LM or Position.LW ? StrongFoot.Left : StrongFoot.Right,
            MainSkill        = Math.Round(Math.Clamp(skill, MinSkill, MaxGeneratedSkill), 1),
            Talent           = RollTalent(),
            DateOfBirth      = today.AddYears(-age).AddDays(-_random.Next(365)),
            HairColor        = (HairColor)_random.Next(5),
            HairStyle        = (HairStyle)_random.Next(3),
            IsDomesticPlayer = true,
            Condition        = 70,
            Freshness        = 100,
            Motivation       = 70,
            Form             = 10
        };

        double skills = SkillCatalog.GetExpectedCount(player.MainSkill);
        while (skills > 0)
        {
            if (_random.NextDouble() < skills) SkillCatalog.AddSkill(player, _random);
            skills -= 1.0;
        }

        return player;
    }

    /// <summary>A club name that is not taken yet.</summary>
    public string CreateTeamName(string countryCode, ISet<string> usedNames)
    {
        var names = GetNames(countryCode);

        // First every city once, a second club of a city only when there are no more cities
        foreach (bool allowSecondClub in new[] { false, true })
        {
            foreach (var city in names.Cities.OrderBy(_ => _random.Next()))
            {
                if (!allowSecondClub && usedNames.Any(n => n.Contains(city))) continue;

                foreach (var pattern in names.ClubPatterns.OrderBy(_ => _random.Next()))
                {
                    string name = string.Format(pattern, city);
                    if (usedNames.Add(name)) return name;
                }
            }
        }
        throw new InvalidOperationException($"Not enough club names for {countryCode} in names.json.");
    }

    private NameList GetNames(string countryCode) =>
        // Countries that were added in the editor can be without names
        _names.TryGetValue(countryCode, out var names) || _names.TryGetValue(FallbackNames, out names)
            ? names
            : throw new InvalidOperationException($"No names for {countryCode} in names.json.");

    public static int GetFreeNumber(Team team)
    {
        var used = team.Players.Select(p => p.ClubJerseyNumber).ToHashSet();
        return Enumerable.Range(1, 200).First(n => !used.Contains(n));
    }

    // Shares of the Anstoss data
    private int RollTalent()
    {
        double roll = _random.NextDouble();
        if (roll < 0.004) return 4;
        if (roll < 0.03) return 3;
        if (roll < 0.19) return 2;
        return roll < 0.53 ? 1 : 0;
    }

    private double NextGaussian() =>
        Math.Sqrt(-2.0 * Math.Log(1.0 - _random.NextDouble())) * Math.Cos(2.0 * Math.PI * _random.NextDouble());

    private T Pick<T>(T[] items) => items[_random.Next(items.Length)];
}
