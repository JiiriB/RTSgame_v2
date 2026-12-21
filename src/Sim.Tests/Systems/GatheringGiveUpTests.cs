using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Tests.GameWorld;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Stavitel, který nemá co těžit (úkol 4.5, CLAUDE.md „Hledání dalšího
    /// ložiska“): náklad nejdřív odnese do skladu, pak čeká u skladu a hráč
    /// dostane jednu hlášku; bez nákladu jde rovnou ke skladu; bez skladu
    /// zůstane stát i s nákladem.
    /// </summary>
    public class GatheringGiveUpTests
    {
        /// <summary>Levý horní roh hlavní budovy (4 × 4: dlaždice 30–33 × 48–51).</summary>
        private static readonly TileCoord MainOrigin = new TileCoord(30, 48);

        private static int Capacity => EconomyWorld.ElfBuilder.CarryCapacity;

        /// <summary>
        /// Částečný (3) i plný (= nosnost) náklad: po vykácení posledního stromu
        /// v dohledu stavitel náklad odevzdá – zásoba hráče vzroste PŘESNĚ
        /// o náklad – a zůstane stát u skladu bez úkolu. Hláška „nemá co těžit“
        /// přijde za celou dobu právě jednou (ne každý krok). Důležité: dřív
        /// náklad „visel“ u stavitele a hráč o surovinu přišel, dokud si toho nevšiml.
        /// </summary>
        [Theory]
        [InlineData(3)]
        [InlineData(10)]
        public void NoNextDeposit_DeliversCargo_ThenWaitsAtStorage(int treeAmount)
        {
            Assert.True(treeAmount <= Capacity);
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 " + treeAmount);
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);
            int start = world.Stock("wood");

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            int notices = 0;
            simulation.RunUntil(
                () =>
                {
                    notices += Count(world, NotificationKind.NothingToGather);
                    return builder.Gatherer!.Phase == GatherPhase.Idle;
                },
                600,
                "odevzdání a konec práce");

            Assert.Equal(start + treeAmount, world.Stock("wood"));
            Assert.Equal(0, builder.Gatherer!.CarriedAmount);
            Assert.True(IsNextToMain(builder));

            FixVec2 standing = builder.Position;
            for (int tick = 0; tick < 300; tick++)
            {
                simulation.Run(1);
                notices += Count(world, NotificationKind.NothingToGather);
            }

            Assert.Equal(1, notices);
            Assert.Equal(GatherPhase.Idle, builder.Gatherer.Phase);
            Assert.False(builder.HasMoveTarget);
            Assert.Equal(standing, builder.Position);
            Assert.Equal(start + treeAmount, world.Stock("wood"));
        }

        /// <summary>
        /// Stavitel bez nákladu, jehož ložisko zmizí (vidí to cestou), jde
        /// rovnou ke skladu a čeká u něj; hláška přijde jednou a nese ID stavitele
        /// (HUD ho po kliknutí na hlášku vybere, úkol 6.3).
        /// </summary>
        [Fact]
        public void NoCargo_GoesStraightToStorage()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(46, 50);
            EntityId tree = world.Deposits[0].Id;

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, tree));
            world.RemoveDeposit(tree); // v dohledu stavitele – jeho tým to ví hned
            simulation.Run(1);
            Assert.Equal(1, Count(world, NotificationKind.NothingToGather));

            // Úkol 6.3: hláška nese stavitele, aby ho šlo v HUD kliknutím vybrat.
            Assert.Equal(builder.Id, world.Notifications.Single(n => n.Kind == NotificationKind.NothingToGather).Subject);
            Assert.Equal(GatherPhase.Idle, builder.Gatherer!.Phase);
            Assert.True(builder.HasMoveTarget);

            int notices = 0;
            simulation.RunUntil(
                () =>
                {
                    notices += Count(world, NotificationKind.NothingToGather);
                    return !builder.HasMoveTarget;
                },
                400,
                "stavitel dojde ke skladu");
            Assert.Equal(0, notices);
            Assert.True(IsNextToMain(builder));
            Assert.Equal(0, builder.Gatherer.CarriedAmount);
        }

        /// <summary>
        /// Je-li v dohledu další ložisko stejné suroviny, platí dřívější chování:
        /// stavitel jde k němu (s částečným nákladem) a žádná hláška nepřijde.
        /// </summary>
        [Fact]
        public void NextDepositInSight_BehavesAsBefore()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 3");
            map.Deposits.Add("tree 54 50");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);
            EntityId second = world.Deposits[1].Id;

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            int notices = 0;
            simulation.RunUntil(
                () =>
                {
                    notices += Count(world, NotificationKind.NothingToGather) + Count(world, NotificationKind.NothingToGatherNoStorage);
                    return world.Deposits.Count == 1;
                },
                200,
                "první strom zmizí");

            Assert.Equal(0, notices);
            Assert.Equal(second, builder.Gatherer!.DepositId);
            Assert.True(builder.Gatherer.HoldsSlot);
            Assert.Equal(3, builder.Gatherer.CarriedAmount);
        }

        /// <summary>
        /// Hráč nemá žádný vhodný sklad: stavitel zůstane stát na místě i s nákladem
        /// (PROVIZORNÍ) a hláška to uvede – jednou.
        /// </summary>
        [Fact]
        public void NoStorage_StandsWithCargo_NoticeSaysSo()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 3");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            Entity builder = world.Builder(51, 50);

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            int notices = 0;
            int otherNotices = 0;
            for (int tick = 0; tick < 300; tick++)
            {
                simulation.Run(1);
                notices += Count(world, NotificationKind.NothingToGatherNoStorage);
                otherNotices += Count(world, NotificationKind.NothingToGather);
            }

            Assert.Equal(1, notices);
            Assert.Equal(0, otherNotices);
            Assert.Equal(GatherPhase.Idle, builder.Gatherer!.Phase);
            Assert.Equal(3, builder.Gatherer.CarriedAmount);
            Assert.Equal(new TileCoord(51, 50), TileCoord.FromPosition(builder.Position));
        }

        /// <summary>
        /// Uložení hry během poslední cesty s nákladem do skladu: hash se nezmění
        /// a obnovená hra pokračuje bit po bitu stejně (odevzdá stejně a skončí u skladu).
        /// </summary>
        [Fact]
        public void Snapshot_DuringFinalTrip_ContinuesIdentically()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 50 50 3");
            Simulation simulation = EconomyWorld.Create(map, seed: 6);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, MainOrigin);
            Entity builder = world.Builder(51, 50);
            world.Builder(44, 44); // další jednotka – ať je ve stavu víc než jeden stavitel
            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            simulation.RunUntil(() => builder.Gatherer!.Phase == GatherPhase.ToStorage && !builder.Gatherer.DepositId.IsValid, 200, "poslední cesta");
            simulation.Run(5);

            World loaded = BuildingTests.RoundTrip(world);
            Assert.Equal(world.ComputeHash(), loaded.ComputeHash());
            var restored = new Simulation(loaded);
            for (int tick = 0; tick < 1000; tick++)
            {
                simulation.Run(1);
                restored.Run(1);
                if (simulation.TryGetDesyncCheckHash(out ulong expected))
                {
                    Assert.True(restored.TryGetDesyncCheckHash(out ulong actual));
                    Assert.Equal(expected, actual);
                }
            }

            Entity copy = restored.World.GetEntity(builder.Id);
            Assert.Equal(GatherPhase.Idle, copy.Gatherer!.Phase);
            Assert.Equal(world.Stock("wood"), restored.World.Stock("wood"));
            Assert.Equal(world.ComputeHash(), restored.World.ComputeHash());
        }

        /// <summary>Počet hlášek druhu <paramref name="kind"/> pro hráče 0 v posledním kroku.</summary>
        private static int Count(World world, NotificationKind kind) => world.Notifications.Count(n => n.Kind == kind && n.PlayerId == 0);

        /// <summary>Stojí stavitel na dlaždici sousedící s hlavní budovou (8-okolí)?</summary>
        private static bool IsNextToMain(Entity builder)
        {
            TileCoord tile = TileCoord.FromPosition(builder.Position);
            int size = EconomyWorld.ElfMain.Width;
            bool near = tile.X >= MainOrigin.X - 1 && tile.X <= MainOrigin.X + size && tile.Y >= MainOrigin.Y - 1 && tile.Y <= MainOrigin.Y + size;
            bool inside = tile.X >= MainOrigin.X && tile.X < MainOrigin.X + size && tile.Y >= MainOrigin.Y && tile.Y < MainOrigin.Y + size;
            return near && !inside;
        }
    }
}
