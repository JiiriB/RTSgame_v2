using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.GameWorld
{
    /// <summary>
    /// Nastavení zápasu a zásoby surovin (úkol 4.1): bohatost surovin násobí
    /// zásobu ložisek, startovní suroviny plní zásoby hráčů podle rasy – vše
    /// celočíselně a deterministicky; zásoby hráčů i ložisek jsou v hashi
    /// a snapshotu.
    /// </summary>
    public class MatchSettingsTests
    {
        /// <summary>Volby nízká / normální / vysoká (id v <c>match.json</c>).</summary>
        public static readonly TheoryData<string> OptionIds = new TheoryData<string> { "low", "normal", "high" };

        /// <summary>
        /// Zásoby ložisek mapy pro test bohatosti – záměrně LICHÉ a jedna
        /// nejmenší možná (1), aby se ověřilo zaokrouhlení i spodní mez.
        /// </summary>
        private static readonly int[] OddAmounts = { 101, 5001, 333, 1 };

        private static GameData Data => TestMaps.Data;

        /// <summary>
        /// Bohatost 50 / 100 / 200 % vynásobí zásobu VŠECH ložisek mapy, i lichou:
        /// výsledek = ⌊zásoba · procento / 100⌋, nejméně 1. Očekávaná hodnota se
        /// počítá z dat (procento z <c>match.json</c>), ne natvrdo.
        /// </summary>
        [Theory]
        [MemberData(nameof(OptionIds))]
        public void ResourceRichness_ScalesAllDeposits(string richness)
        {
            Map map = MapWithOddDeposits();
            var world = new World(1, map, Data, Settings(richness, "normal", "elves"));
            int percent = Data.Match.FindResourceRichness(richness)!.Percent;

            Assert.Equal(OddAmounts.Length, world.Deposits.Count);
            for (int i = 0; i < OddAmounts.Length; i++)
            {
                int expected = Math.Max(1, (int)((long)OddAmounts[i] * percent / 100));
                Assert.Equal(expected, world.Deposits[i].Amount);
            }
        }

        /// <summary>
        /// Konkrétní příklady zaokrouhlení: lichá čísla při 50 % se zaokrouhlí
        /// DOLŮ (101 → 50, 5001 → 2500, 333 → 166), zásoba 1 neklesne na 0.
        /// </summary>
        [Fact]
        public void LowRichness_RoundsDownButNeverToZero()
        {
            var world = new World(1, MapWithOddDeposits(), Data, Settings("low", "normal", "elves"));
            Assert.Equal(new[] { 50, 2500, 166, 1 }, world.Deposits.Select(d => d.Amount));
        }

        /// <summary>Celočíselné násobení procentem: dolů, bez floatu, i pro velká čísla.</summary>
        [Theory]
        [InlineData(5, 50, 2)]
        [InlineData(333, 50, 166)]
        [InlineData(1, 200, 2)]
        [InlineData(0, 200, 0)]
        [InlineData(1_000_000, 1000, 10_000_000)]
        public void ApplyPercent_IsIntegerFloor(int amount, int percent, int expected)
        {
            Assert.Equal(expected, MatchOptions.ApplyPercent(amount, percent));
        }

        /// <summary>
        /// Startovní suroviny nízké / normální / vysoké odpovídají datům rasy
        /// vynásobeným procentem volby; ocel a dračí sklo jsou vždy 0.
        /// Platí pro obě rasy prototypu.
        /// </summary>
        [Theory]
        [MemberData(nameof(OptionIds))]
        public void StartingResources_MatchDataForEveryRace(string starting)
        {
            int percent = Data.Match.FindStartingResources(starting)!.Percent;
            var world = new World(1, TwoStartMap(), Data, Settings("normal", starting, "elves", "undead"));

            for (int player = 0; player < 2; player++)
            {
                RaceDef race = Data.GetRace(player == 0 ? "elves" : "undead");
                PlayerResources resources = world.GetResources(player);
                Assert.Equal(race.Resources, resources.ResourceIds);
                foreach (string resourceId in race.Resources)
                {
                    Assert.Equal(race.GetStartingAmount(resourceId) * percent / 100, resources.Get(resourceId));
                }

                Assert.Equal(0, resources.Get("steel"));
                Assert.Equal(0, resources.Get("dragonglass"));
            }
        }

        /// <summary>
        /// Normální startovní suroviny = hodnoty z CLAUDE.md (bohatství 200,
        /// dřevo 100, kámen 100, jídlo 100). Kontrola, že data odpovídají rozhodnutí.
        /// </summary>
        [Fact]
        public void NormalStartingResources_MatchSpecification()
        {
            var world = new World(1, TwoStartMap(), Data, Settings("normal", "normal", "elves"));
            PlayerResources resources = world.GetResources(0);
            Assert.Equal(200, resources.Get("wealth"));
            Assert.Equal(100, resources.Get("wood"));
            Assert.Equal(100, resources.Get("stone"));
            Assert.Equal(100, resources.Get("food"));
        }

        /// <summary>Hráč, který v nastavení není (a svět bez nastavení), má prázdnou sadu surovin.</summary>
        [Fact]
        public void PlayersWithoutSetup_HaveNoResources()
        {
            var world = new World(1, TwoStartMap(), Data, Settings("normal", "normal", "elves"));
            Assert.Empty(world.GetResources(1).ResourceIds);
            Assert.Empty(new World(1, TestMaps.OpenLand).GetResources(0).ResourceIds);
            Assert.Throws<ArgumentException>(() => world.GetResources(0).Get("mana"));
        }

        /// <summary>Týmy a rasy z nastavení zápasu: týmy platí stejně jako u konstruktoru se seznamem týmů.</summary>
        [Fact]
        public void TeamsAndRaces_ComeFromSettings()
        {
            var settings = new MatchSettings(new[] { new PlayerSetup(1, "elves"), new PlayerSetup(1, "undead") }, "normal", "normal");
            var world = new World(1, TwoStartMap(), Data, settings);
            Assert.True(world.AreAllies(0, 1));
            Assert.Equal(1, world.TeamOf(0));
            Assert.Equal("elves", world.GetRace(0));
            Assert.Equal("undead", world.GetRace(1));
            Assert.Equal(string.Empty, world.GetRace(2));
        }

        /// <summary>
        /// Neplatné nastavení se odmítne hned při vytvoření světa: neznámá rasa
        /// nebo volba, víc hráčů než startů na mapě, neplatný tým.
        /// </summary>
        [Fact]
        public void InvalidSettings_AreRejected()
        {
            Map map = TwoStartMap();
            Assert.Throws<ArgumentException>(() => new World(1, map, Data, Settings("normal", "normal", "orcs")));
            Assert.Throws<ArgumentException>(() => new World(1, map, Data, Settings("infinite", "normal", "elves")));
            Assert.Throws<ArgumentException>(() => new World(1, map, Data, Settings("normal", "huge", "elves")));
            Assert.Throws<ArgumentException>(() => new World(1, map, Data, Settings("normal", "normal", "elves", "elves", "elves")));
            Assert.Throws<ArgumentException>(() => new World(1, map, Data, new MatchSettings(new[] { new PlayerSetup(9, "elves") }, "normal", "normal")));
        }

        /// <summary>Výchozí nastavení bere volby <c>default_*</c> z dat (normální / normální).</summary>
        [Fact]
        public void DefaultSettings_UseDataDefaults()
        {
            MatchSettings settings = MatchSettings.WithDefaults(Data, new[] { new PlayerSetup(0, "elves") });
            Assert.Equal(Data.Match.DefaultResourceRichness, settings.ResourceRichness);
            Assert.Equal(Data.Match.DefaultStartingResources, settings.StartingResources);
        }

        /// <summary>
        /// Hash obsahuje zásoby hráčů i ložisek a rasy hráčů: jiné startovní
        /// suroviny, jiná bohatost nebo jiná rasa (i se stejnou sadou surovin)
        /// = jiný hash; stejné nastavení = stejný hash (deterministicky).
        /// </summary>
        [Fact]
        public void Hash_IncludesPlayerAndDepositResources()
        {
            Map map = MapWithOddDeposits();
            ulong baseline = new World(1, map, Data, Settings("normal", "normal", "elves")).ComputeHash();
            Assert.Equal(baseline, new World(1, map, Data, Settings("normal", "normal", "elves")).ComputeHash());
            Assert.NotEqual(baseline, new World(1, map, Data, Settings("normal", "high", "elves")).ComputeHash());
            Assert.NotEqual(baseline, new World(1, map, Data, Settings("high", "normal", "elves")).ComputeHash());
            Assert.NotEqual(baseline, new World(1, map, Data, Settings("normal", "normal", "undead")).ComputeHash());
        }

        /// <summary>
        /// Snapshot uloží a obnoví zásoby hráčů i (vynásobené) zásoby ložisek;
        /// hash se nezmění a obnovená simulace pokračuje stejně jako původní.
        /// </summary>
        [Fact]
        public void Snapshot_PreservesResources_AndContinuesIdentically()
        {
            Map map = MapWithOddDeposits();
            var original = new Simulation(3, map, Data, Settings("high", "low", "elves", "undead"));
            Entity unit = original.World.CreateUnit(0, Data.GetUnit("elves_builder"), new TileCoord(50, 50).Center);
            original.Step(new[] { new MoveCommand(0, 0, unit.Id, new TileCoord(90, 70).Center) });

            World loaded = RoundTrip(original.World, map);
            Assert.Equal(original.World.ComputeHash(), loaded.ComputeHash());
            for (int player = 0; player < 2; player++)
            {
                Assert.Equal(original.World.GetRace(player), loaded.GetRace(player));
                Assert.Equal(original.World.GetResources(player).ResourceIds, loaded.GetResources(player).ResourceIds);
                Assert.Equal(original.World.GetResources(player).Amounts, loaded.GetResources(player).Amounts);
            }

            Assert.Equal(original.World.Deposits.Select(d => d.Amount), loaded.Deposits.Select(d => d.Amount));

            var copy = new Simulation(loaded);
            for (int tick = 0; tick < 50; tick++)
            {
                original.Step(Array.Empty<Command>());
                copy.Step(Array.Empty<Command>());
            }

            Assert.Equal(original.World.ComputeHash(), copy.World.ComputeHash());
        }

        /// <summary>
        /// DETERMINISMUS: dva zápasy na testovací mapě pro 2 hráče se stejným
        /// seedem, nastavením a Commandy mají po 1 000 krocích stejný hash
        /// (porovnáno v každém kontrolním kroku desyncu).
        /// </summary>
        [Fact]
        public void TwoMatches_SameSettingsAndCommands_StayIdentical()
        {
            const int Ticks = 1000;
            Map map = MapLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), Data);
            Simulation a = CreateMatch(map);
            Simulation b = CreateMatch(map);

            for (int tick = 0; tick < Ticks; tick++)
            {
                IReadOnlyList<Command> commands = CommandsFor(a.World, tick, map);
                a.Step(commands);
                b.Step(CommandsFor(b.World, tick, map));
                if (a.TryGetDesyncCheckHash(out ulong hashA))
                {
                    Assert.True(b.TryGetDesyncCheckHash(out ulong hashB));
                    Assert.Equal(hashA, hashB);
                }
            }

            Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
        }

        /// <summary>Zápas 1v1 elfové proti nemrtvým s několika staviteli u startů.</summary>
        private static Simulation CreateMatch(Map map)
        {
            var simulation = new Simulation(77, map, Data, Settings("low", "high", "elves", "undead"));
            for (int player = 0; player < 2; player++)
            {
                TileCoord start = map.StartPositions[player];
                UnitDef builder = Data.GetUnit(player == 0 ? "elves_builder" : "undead_builder");
                for (int i = 0; i < 5; i++)
                {
                    simulation.World.CreateUnit(player, builder, new TileCoord(start.X - 2 + i, start.Y).Center);
                }
            }

            return simulation;
        }

        /// <summary>
        /// Pevný „scénář“ příkazů: každých 100 kroků pošle hráč své jednotky
        /// střídavě ke středu mapy a zpět ke startu. Stejný stav = stejné příkazy.
        /// </summary>
        private static IReadOnlyList<Command> CommandsFor(World world, int tick, Map map)
        {
            const int Period = 100;
            if (tick % Period != 0)
            {
                return Array.Empty<Command>();
            }

            var commands = new List<Command>();
            for (int player = 0; player < 2; player++)
            {
                List<EntityId> ids = world.Entities.Where(e => e.OwnerId == player).Select(e => e.Id).ToList();
                TileCoord start = map.StartPositions[player];
                FixVec2 target = (tick / Period) % 2 == 0 ? new TileCoord((start.X + 128) / 2, (start.Y + 128) / 2).Center : start.Center;
                commands.Add(new MoveCommand(player, tick, ids, target));
            }

            return commands;
        }

        private static MatchSettings Settings(string richness, string starting, params string[] races)
        {
            var players = new List<PlayerSetup>();
            for (int player = 0; player < races.Length; player++)
            {
                players.Add(new PlayerSetup(player, races[player]));
            }

            return new MatchSettings(players, richness, starting);
        }

        /// <summary>Otevřená souš 128 × 128 se dvěma starty a bez ložisek.</summary>
        private static Map TwoStartMap()
        {
            var builder = new MapTextBuilder(128, 128);
            builder.Starts.Add("1 120 120");
            return TestMaps.Parse(builder.Build());
        }

        /// <summary>Mapa se dvěma starty a ložisky s přepsanými lichými zásobami (<see cref="OddAmounts"/>).</summary>
        private static Map MapWithOddDeposits()
        {
            var builder = new MapTextBuilder(128, 128);
            builder.Starts.Add("1 120 120");
            builder.Deposits.Add("tree 10 10 " + OddAmounts[0]);
            builder.Deposits.Add("gold_mine_large 20 20 " + OddAmounts[1]);
            builder.Deposits.Add("stone_quarry_small 30 30 " + OddAmounts[2]);
            builder.Deposits.Add("berry_bush 40 40 " + OddAmounts[3]);
            return TestMaps.Parse(builder.Build());
        }

        private static World RoundTrip(World world, Map map)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                world.WriteSnapshot(writer);
            }

            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            return World.ReadSnapshot(reader, map);
        }
    }
}
