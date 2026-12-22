using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Ladicí příkazy panelu F3 (doplněk 6.4). Hlavní je, že fungují JEN v zápasu, který
    /// je povolil (jinak by šlo v multiplayeru podvádět), a že jsou deterministické.
    /// </summary>
    public class DebugCommandTests
    {
        private const int Me = 0;
        private const int Foe = 1;

        /// <summary>Bez povolení se každý ladicí příkaz odmítne s hláškou a stav se nezmění.</summary>
        [Fact]
        public void NotAllowed_AllAreRejected()
        {
            Simulation simulation = Create(allow: false);
            World world = simulation.World;
            int wealth = world.Stock("wealth");
            int limit = world.PopulationLimit;

            simulation.Step(AllCommands(world.CurrentTick));

            Assert.Equal(wealth, world.Stock("wealth"));
            Assert.Equal(limit, world.PopulationLimit);
            Assert.Empty(world.Entities);
            Assert.Equal(4, world.Notifications.Count);
            Assert.All(world.Notifications, n => Assert.Equal(NotificationKind.CommandRejected, n.Kind));
        }

        /// <summary>Suroviny: přičte se ke KAŽDÉ surovině rasy a jen tomu, kdo příkaz vydal.</summary>
        [Fact]
        public void AddResources_RaisesEveryResourceOfPlayer()
        {
            Simulation simulation = Create();
            World world = simulation.World;
            int[] mine = world.GetResources(Me).Amounts.ToArray();
            int[] foe = world.GetResources(Foe).Amounts.ToArray();

            simulation.Order(tick => new DebugAddResourcesCommand(Me, tick, 1000));

            Assert.Equal(mine.Select(amount => amount + 1000), world.GetResources(Me).Amounts);
            Assert.Equal(foe, world.GetResources(Foe).Amounts);
        }

        /// <summary>Nesmyslné množství se odmítne – přetečení by shodilo simulaci všem hráčům.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(DebugAddResourcesCommand.MaxStock)]
        [InlineData(int.MaxValue)]
        public void AddResources_InvalidAmount_IsRejected(int amount)
        {
            Simulation simulation = Create();
            int wealth = simulation.World.Stock("wealth");
            simulation.Order(tick => new DebugAddResourcesCommand(Me, tick, amount));
            Assert.Equal(wealth, simulation.World.Stock("wealth"));
        }

        /// <summary>Limit populace se změní; hodnoty mimo meze snapshotu se odmítnou.</summary>
        [Fact]
        public void SetPopulationLimit_ChangesLimit_WithinBounds()
        {
            Simulation simulation = Create();
            simulation.Order(tick => new DebugSetPopulationLimitCommand(Me, tick, 10));
            Assert.Equal(10, simulation.World.PopulationLimit);

            simulation.Order(tick => new DebugSetPopulationLimitCommand(Me, tick, 0));
            simulation.Order(tick => new DebugSetPopulationLimitCommand(Me, tick, DataLimits.MaxPopulationLimit + 1));
            Assert.Equal(10, simulation.World.PopulationLimit);
        }

        /// <summary>
        /// Jednotka vznikne zvolenému hráči (i nepříteli) u bodu; opakování na stejném
        /// místě nevytvoří překryv (kapacita dlaždice je hlídaná vlastnost pohybu).
        /// </summary>
        [Fact]
        public void CreateUnit_AtPoint_WithoutOverlap()
        {
            Simulation simulation = Create();
            World world = simulation.World;
            FixVec2 point = new TileCoord(60, 60).Center;
            const int Count = 12;
            simulation.Step(Enumerable.Range(0, Count)
                .Select(_ => (Command)new DebugCreateUnitCommand(Me, world.CurrentTick, "undead_warrior", Foe, point)).ToList());

            Assert.Equal(Count, world.Entities.Count);
            Assert.All(world.Entities, unit => Assert.Equal(Foe, unit.OwnerId));
            for (int a = 0; a < Count; a++)
            {
                for (int b = a + 1; b < Count; b++)
                {
                    long reach = world.Entities[a].CollisionRadius.Raw + world.Entities[b].CollisionRadius.Raw;
                    Assert.True(FixVec2.DistanceSquared(world.Entities[a].Position, world.Entities[b].Position).Raw * Fix.Scale >= (reach * reach) - Fix.Scale);
                }
            }
        }

        /// <summary>Neznámý typ, hráč mimo zápas a bod mimo mapu se odmítnou (bez výjimky).</summary>
        [Fact]
        public void CreateUnit_InvalidParameters_AreRejected()
        {
            Simulation simulation = Create();
            FixVec2 point = new TileCoord(60, 60).Center;
            simulation.Order(tick => new DebugCreateUnitCommand(Me, tick, "nonsense", Me, point));
            simulation.Order(tick => new DebugCreateUnitCommand(Me, tick, "elves_warrior", 5, point));
            simulation.Order(tick => new DebugCreateUnitCommand(Me, tick, "elves_warrior", 99, point));
            simulation.Order(tick => new DebugCreateUnitCommand(Me, tick, "elves_warrior", Me, new TileCoord(5000, 5).Center));
            Assert.Empty(simulation.World.Entities);
        }

        /// <summary>
        /// Každý druh hlášky jde ukázat, dostane ho jen žadatel a stav (hash) zůstane
        /// stejný jako bez příkazu – hlášky jsou výstup kroku. Hlídá i nový druh bez ukázky.
        /// </summary>
        [Fact]
        public void Notify_EveryKind_WithoutChangingState()
        {
            Simulation simulation = Create();
            Simulation plain = Create();
            foreach (NotificationKind kind in System.Enum.GetValues<NotificationKind>())
            {
                simulation.Order(tick => new DebugNotifyCommand(Me, tick, kind));
                plain.Step(new List<Command>());

                PlayerNotification notification = Assert.Single(simulation.World.Notifications);
                Assert.Equal(kind, notification.Kind);
                Assert.Equal(Me, notification.PlayerId);
                Assert.Equal(plain.World.ComputeHash(), simulation.World.ComputeHash());
            }
        }

        /// <summary>
        /// DETERMINISMUS a uložení: dvě simulace se stejnými ladicími příkazy mají 1 000
        /// kroků stejný hash; načtená hra má stejný hash a ladění zůstane povolené.
        /// </summary>
        [Fact]
        public void Deterministic_AndSurvivesSnapshot()
        {
            Simulation a = Create();
            Simulation b = Create();
            for (int tick = 0; tick < 1000; tick++)
            {
                var commands = tick % 100 == 0 ? AllCommands(tick) : new List<Command>();
                a.Step(commands);
                b.Step(commands);
                Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
            }

            World loaded = CombatSnapshot.RoundTrip(a.World);
            Assert.True(loaded.DebugCommandsAllowed);
            Assert.Equal(a.World.ComputeHash(), loaded.ComputeHash());
        }

        /// <summary>Povolení je ve stavu: zápasy, které se liší jen jím, mají jiný hash (desync se pozná hned).</summary>
        [Fact]
        public void Permission_IsPartOfHash()
        {
            Assert.NotEqual(Create(allow: true).World.ComputeHash(), Create(allow: false).World.ComputeHash());
        }

        private static List<Command> AllCommands(int tick) => new List<Command>
        {
            new DebugAddResourcesCommand(Me, tick, 1000),
            new DebugSetPopulationLimitCommand(Me, tick, 50),
            new DebugCreateUnitCommand(Me, tick, "elves_warrior", tick % 200 == 0 ? Me : Foe, new TileCoord(60, 60).Center),
            new DebugNotifyCommand(Me, tick, NotificationKind.MatchWon),
        };

        private static Simulation Create(bool allow = true)
        {
            var players = new[] { new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead") };
            var settings = new MatchSettings(players, "normal", "normal") { AllowDebugCommands = allow };
            return new Simulation(1, TestMaps.Parse(EconomyWorld.Map().Build()), TestMaps.Data, settings);
        }
    }
}
