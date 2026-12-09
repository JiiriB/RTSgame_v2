using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Tests.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Úpravy výroby z úkolu 4.5: délka fronty 5 (z dat), výroba zablokovaná
    /// nepřítelem a vracení podle SKUTEČNĚ zaplacené částky (fronta i stavba),
    /// i po změně ceny v datech a po uložení hry.
    /// </summary>
    public class ProductionQueueTests
    {
        /// <summary>Levý horní roh hlavní budovy (4 × 4: dlaždice 30–33 × 48–51, okolí 29–34 × 47–52).</summary>
        private static readonly TileCoord MainOrigin = new TileCoord(30, 48);

        /// <summary>Levý horní roh druhé hlavní budovy.</summary>
        private static readonly TileCoord SecondOrigin = new TileCoord(60, 48);

        /// <summary>
        /// Délka fronty je v datech (5) a platí pro KAŽDOU budovu zvlášť: pět položek
        /// se zařadí, šestá se odmítne s hláškou „fronta je plná“ a nic se neodečte;
        /// druhá budova má vlastní frontu na 5. Po dokončení i po zrušení položky
        /// jde zařadit další.
        /// </summary>
        [Fact]
        public void QueueHoldsFive_SixthRejected_PerBuilding()
        {
            Assert.Equal(5, TestMaps.Data.Match.ProductionQueueLimit);
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map(), 1, "high", new PlayerSetup(0, "undead"), new PlayerSetup(1, "elves"));
            World world = simulation.World;
            BuildingDef mainDef = TestMaps.Data.GetBuilding("undead_main_building");
            UnitDef builder = TestMaps.Data.GetUnit("undead_builder");
            Building first = world.CreateBuilding(0, mainDef, MainOrigin);
            Building second = world.CreateBuilding(0, mainDef, SecondOrigin);

            foreach (Building building in new[] { first, second })
            {
                for (int i = 0; i < 5; i++)
                {
                    simulation.Order(tick => new ProduceUnitCommand(0, tick, building.Id, builder.Id));
                    Assert.Equal(0, simulation.LastRejectedCommandCount);
                }

                int[] before = Stock(world);
                Assert.Equal(ProductionProblem.QueueFull, new ProduceUnitCommand(0, world.CurrentTick, building.Id, builder.Id).Check(world));
                simulation.Order(tick => new ProduceUnitCommand(0, tick, building.Id, builder.Id));
                PlayerNotification notice = Assert.Single(world.Notifications);
                Assert.Equal(NotificationKind.CommandRejected, notice.Kind);
                Assert.Equal(ProductionProblem.QueueFull, notice.ProductionProblem);
                Assert.Equal(before, Stock(world));
                Assert.Equal(5, building.ProductionQueue.Count);
            }

            // Zrušení uvolní místo ve frontě.
            int last = first.ProductionQueue[4].Id;
            simulation.Order(tick => new CancelProductionCommand(0, tick, first.Id, last));
            Assert.Equal(ProductionProblem.None, new ProduceUnitCommand(0, world.CurrentTick, first.Id, builder.Id).Check(world));

            // Dokončení uvolní místo ve frontě druhé budovy.
            simulation.RunUntil(() => second.ProductionQueue.Count == 4, builder.BuildTime + 10, "první jednotka vznikne");
            Assert.Equal(ProductionProblem.None, new ProduceUnitCommand(0, world.CurrentTick, second.Id, builder.Id).Check(world));
        }

        /// <summary>
        /// Nepřítel může zablokovat výrobu (potvrzeno): nepřátelské jednotky na
        /// všech dlaždicích kolem budovy – jednotka nevznikne a výroba čeká na 100 %.
        /// Po odchodu nepřátel vznikne. Zrušení položky během blokace vrátí 100 %.
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EnemiesAroundBuilding_BlockProduction(bool cancelWhileBlocked)
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map(), 1, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
            World world = simulation.World;
            Building main = world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            UnitDef builder = EconomyWorld.ElfBuilder;
            var enemies = new List<Entity>();
            foreach (TileCoord tile in ProductionSystem.ExitRing(main.Origin, main.Width, main.Height))
            {
                enemies.Add(world.CreateUnit(1, TestMaps.Data.GetUnit("undead_warrior"), tile.Center));
            }

            int[] before = Stock(world);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, builder.Id));
            simulation.Run(builder.BuildTime + 100);
            Assert.Equal(ProductionHold.NoExit, main.Hold);
            Assert.Equal(builder.BuildTime, main.ProductionProgress);
            Assert.DoesNotContain(world.Entities, e => e.OwnerId == 0);

            if (cancelWhileBlocked)
            {
                int item = main.ProductionQueue[0].Id;
                simulation.Order(tick => new CancelProductionCommand(0, tick, main.Id, item));
                Assert.Equal(before, Stock(world));
                Assert.Empty(main.ProductionQueue);
                return;
            }

            simulation.Order(tick => new MoveCommand(1, tick, enemies.Select(e => e.Id).ToList(), new TileCoord(90, 90).Center));
            simulation.RunUntil(() => world.Entities.Any(e => e.OwnerId == 0), 300, "jednotka vznikne po odchodu nepřátel");
            Assert.Equal(ProductionHold.None, main.Hold);
            Assert.Empty(main.ProductionQueue);
        }

        /// <summary>
        /// Zaplacená cena: položka zařazená za cenu X vrátí při zrušení PŘESNĚ X,
        /// i když se mezitím cena jednotky v datech změnila (test ji změní za běhu
        /// na vlastní kopii dat). Zničení budovy vrátí součet uložených částek celé
        /// fronty. Uložení a načtení hry uloženou částku zachová.
        /// </summary>
        [Fact]
        public void QueueRefund_UsesPaidAmount_EvenAfterDataChange_AndSnapshot()
        {
            GameData data = GameDataLoader.Load(RepoPaths.DataDirectory);
            Simulation simulation = FreshMatch(data);
            World world = simulation.World;
            UnitDef builder = world.Map.FindUnitType("elves_builder")!;
            Building main = world.CreateBuilding(0, world.Map.FindBuildingType("elves_main_building")!, MainOrigin);
            int[] start = Stock(world);

            IReadOnlyList<ResourceAmount> oldCost = builder.Cost;
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, builder.Id));
            var newCost = new[] { new ResourceAmount("food", 3), new ResourceAmount("wealth", 97) };
            SetCost(builder, newCost);
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, builder.Id));
            simulation.Order(tick => new ProduceUnitCommand(0, tick, main.Id, builder.Id));
            Assert.Equal(oldCost, main.ProductionQueue[0].PaidCost);
            Assert.Equal(newCost, main.ProductionQueue[1].PaidCost);

            World loaded = BuildingTests.RoundTrip(world);
            Assert.Equal(world.ComputeHash(), loaded.ComputeHash());
            loaded.TryGetBuilding(main.Id, out Building? loadedMain);
            Assert.Equal(oldCost, loadedMain!.ProductionQueue[0].PaidCost);
            var restored = new Simulation(loaded);

            foreach (Simulation sim in new[] { simulation, restored })
            {
                World w = sim.World;
                w.TryGetBuilding(main.Id, out Building? b);
                int firstItem = b!.ProductionQueue[0].Id;
                sim.Order(tick => new CancelProductionCommand(0, tick, b.Id, firstItem));
                int[] expected = Add((int[])start.Clone(), newCost, -2);
                Assert.Equal(expected, Stock(w));

                w.DestroyBuilding(b.Id);
                Assert.Equal(start, Stock(w));
            }
        }

        /// <summary>
        /// Zrušení stavby vrací 50 % ULOŽENÉ ceny stavby, ne aktuální ceny z dat
        /// (cena kasáren se po zahájení stavby v datech změní).
        /// </summary>
        [Fact]
        public void BuildCancel_RefundsHalfOfPaidCost_EvenAfterDataChange()
        {
            GameData data = GameDataLoader.Load(RepoPaths.DataDirectory);
            Simulation simulation = FreshMatch(data);
            World world = simulation.World;
            BuildingDef barracks = world.Map.FindBuildingType("elves_barracks")!;
            IReadOnlyList<ResourceAmount> oldCost = barracks.Cost;
            Entity builder = world.CreateUnit(0, world.Map.FindUnitType("elves_builder")!, new TileCoord(59, 51).Center);
            int[] start = Stock(world);
            var origin = new TileCoord(60, 50);

            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, barracks.Id, origin));
            Building site = Assert.Single(world.Buildings);
            Assert.Equal(oldCost, site.PaidCost);
            SetCost(barracks, new[] { new ResourceAmount("stone", 999), new ResourceAmount("wealth", 999), new ResourceAmount("wood", 999) });

            simulation.Run(50);
            simulation.Order(tick => new CancelBuildCommand(0, tick, barracks.Id, origin));
            int[] expected = Add((int[])start.Clone(), oldCost, -1);
            foreach (ResourceAmount item in oldCost)
            {
                expected[Index(item.ResourceId)] += item.Amount / 2;
            }

            Assert.Equal(expected, Stock(world));
        }

        /// <summary>Zápas na vlastní (měnitelné) kopii dat – elfové proti nemrtvým, vysoké suroviny.</summary>
        private static Simulation FreshMatch(GameData data)
        {
            Map map = MapLoader.Parse(EconomyWorld.Map().Build(), "test.map", data);
            var players = new[] { new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead") };
            return new Simulation(1, map, data, new MatchSettings(players, "normal", "high"));
        }

        /// <summary>
        /// Změní cenu typu jednotky nebo budovy na kopii dat (simulace změny dat
        /// mezi verzemi hry). Vlastnost má jen <c>init</c>, proto reflexe – jen v testu.
        /// </summary>
        private static void SetCost(object definition, IReadOnlyList<ResourceAmount> cost)
        {
            definition.GetType().GetProperty("Cost")!.SetValue(definition, cost);
        }

        /// <summary>Zásoby hráče 0 v pořadí sady rasy.</summary>
        private static int[] Stock(World world) => world.GetResources(0).Amounts.ToArray();

        /// <summary>Přičte <paramref name="times"/> × cenu k zásobám elfů (záporné = odečtení).</summary>
        private static int[] Add(int[] stock, IReadOnlyList<ResourceAmount> cost, int times)
        {
            foreach (ResourceAmount item in cost)
            {
                stock[Index(item.ResourceId)] += item.Amount * times;
            }

            return stock;
        }

        /// <summary>Index suroviny v sadě elfů.</summary>
        private static int Index(string resourceId) => TestMaps.Data.GetRace("elves").Resources.ToList().IndexOf(resourceId);
    }
}
