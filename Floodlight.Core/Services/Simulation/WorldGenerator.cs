using Floodlight.Core.Models;
using Floodlight.Core.Services;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;

namespace Floodlight.Core.Services.Simulation;

public static class WorldGenerator
{
    private static readonly Random _random = new();
    private static readonly string[] _firstNames = { "Hans", "Thomas", "Michael", "Stefan", "Andreas", "Markus", "Peter", "Klaus", "Christian", "Jürgen", "Lukas", "Felix", "David", "Paul", "Jonas", "Leon", "Finn", "Elias", "Ben", "Luis" };
    private static readonly string[] _lastNames = { "Müller", "Schmidt", "Schneider", "Fischer", "Weber", "Meyer", "Wagner", "Becker", "Schulz", "Hoffmann", "Schäfer", "Koch", "Bauer", "Richter", "Klein", "Wolf", "Schröder", "Neumann", "Schwarz", "Zimmermann" };

    public static GameWorld GenerateTestWorld()
    {
        var world = new GameWorld { CurrentDate = new DateTime(2025, 7, 1) };
        world.Countries.Add(CreateCountry("Germany", "DE", 4));
        return world;
    }

    private static Country CreateCountry(string name, string code, int tiers)
    {
        var country = new Country { Name = name, Code = code };
        const int teamsPerLeague = 18;
        const int promotionRelegationSpots = 3;

        for (int i = 1; i <= tiers; i++)
        {
            var league = new League
            {
                Name = $"{name} Division {i}",
                Tier = i,
                RulesId = "Standard",
                Teams = new List<Team>(),
                PromotionSpots = (i > 1) ? promotionRelegationSpots : 0,
                RelegationSpots = (i < tiers) ? promotionRelegationSpots : 0
            };

            float minSkill = 0, maxSkill = 0;
            switch (i)
            {
                case 1: minSkill = 9.0f; maxSkill = 12.5f; break;
                case 2: minSkill = 8.0f; maxSkill = 10.0f; break;
                case 3: minSkill = 6.5f; maxSkill = 8.5f; break;
                case 4: minSkill = 5.0f; maxSkill = 7.0f; break;
                default: minSkill = 4.0f; maxSkill = 6.0f; break;
            }

            float skillRange = maxSkill - minSkill;
            float step = teamsPerLeague > 1 ? skillRange / (teamsPerLeague - 1) : 0;

            for (int t = 0; t < teamsPerLeague; t++)
            {
                float teamBaseSkill = maxSkill - (t * step);
                league.Teams.Add(CreateTeam($"{name} Division {i} Team {t + 1}", teamBaseSkill));
            }
            
            league.InitializeTable();
            country.Leagues.Add(league);
        }

        return country;
    }

    private static Team CreateTeam(string name, float teamBaseSkill)
    {
        var team = new Team { Name = name };
        
        // Assign a default 4-4-2 formation manually since we can't access FormationLibrary here easily
        // (FormationLibrary is in the UI project, WorldGenerator is in Core)
        // Ideally, FormationLibrary should be in Core, but for now, we'll construct a basic one.
        
        var defaultFormation = FormationLibrary.GetDefaultFormations().FirstOrDefault();
        team.Formation = defaultFormation;

        for (int i = 0; i < 22; i++)
        {
            team.Players.Add(CreatePlayer(teamBaseSkill));
        }
        return team;
    }

    private static Player CreatePlayer(float teamSkillLevel)
    {
        byte talent = 1;
        int talentRoll = _random.Next(100);
        if (talentRoll >= 98) talent = 5;
        else if (talentRoll >= 90) talent = 4;
        else if (talentRoll >= 70) talent = 3;
        else if (talentRoll >= 40) talent = 2;

        double u1 = 1.0 - _random.NextDouble();
        double u2 = 1.0 - _random.NextDouble();
        double randStdNormal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        double stdDev = 0.5;
        float skill = teamSkillLevel + (float)(stdDev * randStdNormal);

        if (skill > 12.0f)
        {
            if (talent < 5) skill = 12.0f;
            else if (_random.Next(10) != 0) skill = 12.0f + (float)_random.NextDouble();
        }
        skill = Math.Clamp(skill, 1.0f, 13.0f);

        return new Player
        {
            FirstName = _firstNames[_random.Next(_firstNames.Length)],
            LastName = _lastNames[_random.Next(_lastNames.Length)],
            MainSkill = skill,
            Talent = talent,
            Position = (Position)_random.Next(0, 10),
            Speed = (byte)_random.Next(40, 99),
            Finishing = (byte)_random.Next(40, 99),
            Tackling = (byte)_random.Next(40, 99),
            Passing = (byte)_random.Next(40, 99),
            Heading = (byte)_random.Next(40, 99),
            Technique = (byte)_random.Next(40, 99),
            Form = 10,
            Condition = 100,
            Freshness = 100
        };
    }
}
