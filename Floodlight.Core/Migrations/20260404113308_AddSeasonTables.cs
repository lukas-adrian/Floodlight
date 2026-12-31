using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Floodlight.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddSeasonTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Coaches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    DateOfBirth = table.Column<DateTime>(type: "TEXT", nullable: false),
                    NationalityId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Coaches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Countries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Confederation = table.Column<string>(type: "TEXT", nullable: true),
                    Code = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Countries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LeagueRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    StartMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    StartWeekOfMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    MatchDay = table.Column<int>(type: "INTEGER", nullable: false),
                    WinterBreakStartMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    WinterBreakStartWeek = table.Column<int>(type: "INTEGER", nullable: false),
                    WinterBreakEndMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    WinterBreakEndWeek = table.Column<int>(type: "INTEGER", nullable: false),
                    EndMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    EndWeekOfMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    RoundsPerSeason = table.Column<int>(type: "INTEGER", nullable: false),
                    PointsForWin = table.Column<int>(type: "INTEGER", nullable: false),
                    RelegationSpots = table.Column<int>(type: "INTEGER", nullable: false),
                    RelegationPlayoffSpots = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxForeigners = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxBenchPlayers = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeagueRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Leagues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    CountryId = table.Column<int>(type: "INTEGER", nullable: true),
                    Tier = table.Column<int>(type: "INTEGER", nullable: false),
                    RulesId = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Leagues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Leagues_Countries_CountryId",
                        column: x => x.CountryId,
                        principalTable: "Countries",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Seasons",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LeagueId = table.Column<int>(type: "INTEGER", nullable: false),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentMatchday = table.Column<int>(type: "INTEGER", nullable: false),
                    IsFinished = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Seasons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Seasons_Leagues_LeagueId",
                        column: x => x.LeagueId,
                        principalTable: "Leagues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Teams",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    LeagueId = table.Column<int>(type: "INTEGER", nullable: true),
                    NationalityId = table.Column<int>(type: "INTEGER", nullable: true),
                    CoachId = table.Column<int>(type: "INTEGER", nullable: true),
                    HomeStadium = table.Column<string>(type: "TEXT", nullable: false),
                    RivalTeamId = table.Column<int>(type: "INTEGER", nullable: true),
                    InternationalPrestige = table.Column<int>(type: "INTEGER", nullable: false),
                    DomesticPrestige = table.Column<int>(type: "INTEGER", nullable: false),
                    TransferBudgetEur = table.Column<long>(type: "INTEGER", nullable: false),
                    ClubWorthEur = table.Column<long>(type: "INTEGER", nullable: false),
                    StartingXiAverageAge = table.Column<float>(type: "REAL", nullable: false),
                    WholeTeamAverageAge = table.Column<float>(type: "REAL", nullable: false),
                    DefensiveStyle = table.Column<string>(type: "TEXT", nullable: false),
                    OffensiveStyle = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Teams", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Teams_Coaches_CoachId",
                        column: x => x.CoachId,
                        principalTable: "Coaches",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Teams_Leagues_LeagueId",
                        column: x => x.LeagueId,
                        principalTable: "Leagues",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MatchResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SeasonId = table.Column<int>(type: "INTEGER", nullable: false),
                    Matchday = table.Column<int>(type: "INTEGER", nullable: false),
                    HomeTeamId = table.Column<int>(type: "INTEGER", nullable: false),
                    AwayTeamId = table.Column<int>(type: "INTEGER", nullable: false),
                    HomeGoals = table.Column<int>(type: "INTEGER", nullable: false),
                    AwayGoals = table.Column<int>(type: "INTEGER", nullable: false),
                    IsPlayed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchResults_Seasons_SeasonId",
                        column: x => x.SeasonId,
                        principalTable: "Seasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchResults_Teams_AwayTeamId",
                        column: x => x.AwayTeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchResults_Teams_HomeTeamId",
                        column: x => x.HomeTeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Players",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FullName = table.Column<string>(type: "TEXT", nullable: false),
                    ShortName = table.Column<string>(type: "TEXT", nullable: false),
                    DateOfBirth = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TeamId = table.Column<int>(type: "INTEGER", nullable: true),
                    NationalityId = table.Column<int>(type: "INTEGER", nullable: true),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    SidePosition = table.Column<int>(type: "INTEGER", nullable: true),
                    StrongFoot = table.Column<int>(type: "INTEGER", nullable: false),
                    SkinColor = table.Column<int>(type: "INTEGER", nullable: false),
                    HairColor = table.Column<int>(type: "INTEGER", nullable: false),
                    HairStyle = table.Column<int>(type: "INTEGER", nullable: false),
                    IsUnshaven = table.Column<bool>(type: "INTEGER", nullable: false),
                    HasBeard = table.Column<bool>(type: "INTEGER", nullable: false),
                    HasMustache = table.Column<bool>(type: "INTEGER", nullable: false),
                    HasGoatee = table.Column<bool>(type: "INTEGER", nullable: false),
                    BeardType = table.Column<int>(type: "INTEGER", nullable: false),
                    Property1 = table.Column<int>(type: "INTEGER", nullable: false),
                    Property2 = table.Column<int>(type: "INTEGER", nullable: false),
                    Character1 = table.Column<int>(type: "INTEGER", nullable: false),
                    Character2 = table.Column<int>(type: "INTEGER", nullable: false),
                    NationalTeamStatus = table.Column<int>(type: "INTEGER", nullable: false),
                    IsDomesticPlayer = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsRetiredFromNationalTeam = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsRetiredFromNationalCaptaincy = table.Column<bool>(type: "INTEGER", nullable: false),
                    ClubJerseyNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    MainSkill = table.Column<double>(type: "REAL", nullable: false),
                    Talent = table.Column<int>(type: "INTEGER", nullable: false),
                    Form = table.Column<double>(type: "REAL", nullable: false),
                    Motivation = table.Column<double>(type: "REAL", nullable: false),
                    Condition = table.Column<double>(type: "REAL", nullable: false),
                    Freshness = table.Column<double>(type: "REAL", nullable: false),
                    InjuryDaysRemaining = table.Column<int>(type: "INTEGER", nullable: false),
                    ValueEur = table.Column<long>(type: "INTEGER", nullable: false),
                    WageEur = table.Column<long>(type: "INTEGER", nullable: false),
                    ContractValidUntil = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Players", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Players_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PlayerMatchStats",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    MatchResultId = table.Column<int>(type: "INTEGER", nullable: false),
                    PlayerId = table.Column<int>(type: "INTEGER", nullable: false),
                    TeamId = table.Column<int>(type: "INTEGER", nullable: false),
                    Goals = table.Column<int>(type: "INTEGER", nullable: false),
                    Assists = table.Column<int>(type: "INTEGER", nullable: false),
                    YellowCards = table.Column<int>(type: "INTEGER", nullable: false),
                    RedCard = table.Column<bool>(type: "INTEGER", nullable: false),
                    MatchRating = table.Column<float>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerMatchStats", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlayerMatchStats_MatchResults_MatchResultId",
                        column: x => x.MatchResultId,
                        principalTable: "MatchResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PlayerMatchStats_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlayerSkill",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PlayerId = table.Column<int>(type: "INTEGER", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                    Progress = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerSkill", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlayerSkill_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Leagues_CountryId",
                table: "Leagues",
                column: "CountryId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchResults_AwayTeamId",
                table: "MatchResults",
                column: "AwayTeamId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchResults_HomeTeamId",
                table: "MatchResults",
                column: "HomeTeamId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchResults_SeasonId",
                table: "MatchResults",
                column: "SeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerMatchStats_MatchResultId",
                table: "PlayerMatchStats",
                column: "MatchResultId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerMatchStats_PlayerId",
                table: "PlayerMatchStats",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_Players_TeamId",
                table: "Players",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerSkill_PlayerId",
                table: "PlayerSkill",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_Seasons_LeagueId",
                table: "Seasons",
                column: "LeagueId");

            migrationBuilder.CreateIndex(
                name: "IX_Teams_CoachId",
                table: "Teams",
                column: "CoachId");

            migrationBuilder.CreateIndex(
                name: "IX_Teams_LeagueId",
                table: "Teams",
                column: "LeagueId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeagueRules");

            migrationBuilder.DropTable(
                name: "PlayerMatchStats");

            migrationBuilder.DropTable(
                name: "PlayerSkill");

            migrationBuilder.DropTable(
                name: "MatchResults");

            migrationBuilder.DropTable(
                name: "Players");

            migrationBuilder.DropTable(
                name: "Seasons");

            migrationBuilder.DropTable(
                name: "Teams");

            migrationBuilder.DropTable(
                name: "Coaches");

            migrationBuilder.DropTable(
                name: "Leagues");

            migrationBuilder.DropTable(
                name: "Countries");
        }
    }
}
