using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Zrušení rozestavěné budovy (úkol 4.5, <see cref="CancelBuildCommand"/>):
    /// vrácení fixně 50 % zaplacené ceny (dolů), uvolnění dlaždic podle znalosti
    /// týmů, zrušení během cesty stavitele bez vracení, odmítnutí hotové a cizí stavby.
    /// </summary>
    public class CancelBuildTests
    {
        /// <summary>Kasárna nemrtvých: cena 150 / 100 / 75 – lichý kámen ověří zaokrouhlení dolů.</summary>
        private const string UndeadBarracks = "undead_barracks";

        /// <summary>Kasárna elfů.</summary>
        private const string ElfBarracks = "elves_barracks";

        /// <summary>Místo stavby nemrtvých (3 × 3: 80–82 × 80–82).</summary>
        private static readonly TileCoord UndeadSite = new TileCoord(80, 80);

        /// <summary>Místo stavby elfů (3 × 3: 60–62 × 50–52).</summary>
        private static readonly TileCoord ElfSite = new TileCoord(60, 50);

        private static GameData Data => TestMaps.Data;

        /// <summary>
        /// Zrušení vrátí PŘESNĚ 50 % zaplacené ceny každé suroviny, zaokrouhleno
        /// dolů (kámen 75 → 37), u základů i u téměř hotové budovy – průběh stavby
        /// nehraje roli. Budova zmizí, dlaždice se uvolní, stavitelé u stavby
        /// stojí bez úkolu. Stavitel téhož příkazu, který ještě šel na místo,
        /// zastaví a NEZALOŽÍ novou stavbu (jinak by hráč zaplatil podruhé).
        /// </summary>
        [Theory]
        [InlineData("foundation")]
        [InlineData("almostDone")]
        public void Cancel_RefundsHalfRoundedDown_AnyProgress(string when)
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            Entity worker = world.Builder(79, 79, owner: 1);
            Entity walker = world.Builder(110, 60, owner: 1);
            if (when == "foundation")
            {
                world.CreateUnit(1, Data.GetUnit("undead_warrior"), new TileCoord(81, 81).Center);
            }

            int[] before = Stock(world, 1);
            simulation.Order(tick => new BuildCommand(1, tick, new[] { worker.Id, walker.Id }, UndeadBarracks, UndeadSite));
            Building site = Assert.Single(world.Buildings);
            if (when == "foundation")
            {
                Assert.Equal(BuildingState.Foundation, site.State);
            }
            else
            {
                simulation.RunUntil(() => site.BuildProgress >= site.RequiredWork - (2 * ConstructionSystem.WorkUnitsPerTick), 2000, "téměř hotovo");
                Assert.False(site.IsComplete);
            }

            Assert.Equal(Paid(before, -1), Stock(world, 1));
            simulation.Order(tick => new CancelBuildCommand(1, tick, UndeadBarracks, UndeadSite));

            int[] expected = Paid(before, -1);
            AddCost(expected, new[] { new ResourceAmount("wealth", 75), new ResourceAmount("wood", 50), new ResourceAmount("stone", 37) });
            Assert.Equal(expected, Stock(world, 1));
            Assert.Empty(world.Buildings);
            Assert.False(world.Obstacles.IsBlocked(81, 81));
            Assert.All(new[] { worker, walker }, b => Assert.Equal(ConstructPhase.Idle, b.Constructor!.Phase));
            Assert.False(worker.HasMoveTarget);
            Assert.False(walker.HasMoveTarget);

            simulation.Run(400);
            Assert.Empty(world.Buildings);
            Assert.Equal(expected, Stock(world, 1));
        }

        /// <summary>
        /// Uvolněné dlaždice jsou změna dynamické vrstvy: vlastní tým o nich ví
        /// hned (vlastní jednotka vede trasu přímo přes místo), nepřítel, který
        /// stavbu viděl, si ji pamatuje a obchází, dokud místo znovu neuvidí.
        /// </summary>
        [Fact]
        public void CanceledSite_OwnUnitPassesAtOnce_EnemyOnlyWhenSeen()
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            Entity builder = world.Builder(58, 51);
            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, ElfBarracks, ElfSite));
            simulation.RunUntil(() => world.Buildings.Count == 1 && world.Buildings[0].IsPlaced, 100, "plocha zablokována");
            Building site = world.Buildings[0];

            // Nepřítel stavbu uvidí a odejde z dohledu.
            Entity scout = world.CreateUnit(1, Data.GetUnit("undead_warrior"), new TileCoord(55, 56).Center);
            simulation.Run(1);
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(1)).Find(site.Id));
            simulation.Order(tick => new MoveCommand(1, tick, scout.Id, new TileCoord(30, 51).Center));
            simulation.RunUntil(() => !scout.HasMoveTarget, 400, "průzkumník odejde");

            simulation.Order(tick => new CancelBuildCommand(0, tick, ElfBarracks, ElfSite));
            Assert.Empty(world.Buildings);
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(0)).Find(site.Id));
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(1)).Find(site.Id));

            Entity own = world.CreateUnit(0, Data.GetUnit("elves_warrior"), new TileCoord(50, 51).Center);
            simulation.Order(tick => new MoveCommand(0, tick, own.Id, new TileCoord(72, 51).Center));
            Assert.Contains(own.Path, tile => site.Covers(tile));

            simulation.Order(tick => new MoveCommand(1, tick, scout.Id, new TileCoord(90, 51).Center));
            Assert.DoesNotContain(scout.Path, tile => site.Covers(tile));
            simulation.RunUntil(() => world.Fog.GetKnowledge(world.TeamOf(1)).Find(site.Id) == null, 400, "nepřítel uvidí prázdné místo");
        }

        /// <summary>
        /// Zrušení, když stavitel teprve jde na místo: suroviny ještě nebyly
        /// odečtené, takže se nic nevrací ani neodečte – stavitel jen zastaví
        /// a stavba nikdy nevznikne.
        /// </summary>
        [Fact]
        public void CancelWhileWalking_IsJustOrderCancel()
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            Entity builder = world.Builder(20, 51);
            int[] before = Stock(world, 0);

            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, ElfBarracks, ElfSite));
            simulation.Run(20);
            Assert.Equal(ConstructPhase.ToSite, builder.Constructor!.Phase);
            Assert.True(new CancelBuildCommand(0, world.CurrentTick, ElfBarracks, ElfSite).IsValid(world));

            simulation.Order(tick => new CancelBuildCommand(0, tick, ElfBarracks, ElfSite));
            Assert.Equal(ConstructPhase.Idle, builder.Constructor.Phase);
            Assert.False(builder.HasMoveTarget);
            Assert.Equal(0, simulation.LastRejectedCommandCount);

            simulation.Run(400);
            Assert.Empty(world.Buildings);
            Assert.Equal(before, Stock(world, 0));
        }

        /// <summary>
        /// Hotovou budovu tímto příkazem zrušit nejde a cizí stavbu také ne:
        /// příkaz se odmítne s hláškou, nic se nevrátí ani nezmizí a cizí stavba
        /// pokračuje.
        /// </summary>
        [Fact]
        public void CancelOfCompleteOrForeignBuilding_IsRejected()
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            Building complete = world.CreateBuilding(0, Data.GetBuilding(ElfBarracks), ElfSite);
            Entity enemyBuilder = world.Builder(79, 79, owner: 1);
            simulation.Order(tick => new BuildCommand(1, tick, enemyBuilder.Id, UndeadBarracks, UndeadSite));
            Building foreign = world.Buildings.Single(b => b.OwnerId == 1);
            int[] own = Stock(world, 0);
            int[] enemy = Stock(world, 1);

            foreach ((string type, TileCoord origin) in new[] { (ElfBarracks, ElfSite), (UndeadBarracks, UndeadSite) })
            {
                Assert.False(new CancelBuildCommand(0, world.CurrentTick, type, origin).IsValid(world));
                simulation.Order(tick => new CancelBuildCommand(0, tick, type, origin));
                PlayerNotification notice = Assert.Single(world.Notifications);
                Assert.Equal(NotificationKind.CommandRejected, notice.Kind);
                Assert.Equal(0, notice.PlayerId);
            }

            Assert.True(world.TryGetBuilding(complete.Id, out _));
            Assert.True(world.TryGetBuilding(foreign.Id, out _));
            Assert.Equal(own, Stock(world, 0));
            Assert.Equal(enemy, Stock(world, 1));
            Assert.Equal(ConstructPhase.Building, enemyBuilder.Constructor!.Phase);
        }

        /// <summary>Zápas s vysokými startovními surovinami (elfové hráč 0, nemrtví hráč 1).</summary>
        private static Simulation RichMatch()
        {
            return EconomyWorld.Create(EconomyWorld.Map(), 1, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
        }

        /// <summary>Zásoby hráče v pořadí sady jeho rasy.</summary>
        private static int[] Stock(World world, int player) => world.GetResources(player).Amounts.ToArray();

        /// <summary>Zásoby nemrtvých po <paramref name="times"/> × ceně kasáren (záporné = odečtení).</summary>
        private static int[] Paid(int[] before, int times)
        {
            int[] result = (int[])before.Clone();
            foreach (ResourceAmount item in Data.GetBuilding(UndeadBarracks).Cost)
            {
                result[Index(item.ResourceId)] += item.Amount * times;
            }

            return result;
        }

        /// <summary>Přičte k zásobám nemrtvých částky <paramref name="amounts"/>.</summary>
        private static void AddCost(int[] stock, IEnumerable<ResourceAmount> amounts)
        {
            foreach (ResourceAmount item in amounts)
            {
                stock[Index(item.ResourceId)] += item.Amount;
            }
        }

        /// <summary>Index suroviny v sadě nemrtvých.</summary>
        private static int Index(string resourceId) => Data.GetRace("undead").Resources.ToList().IndexOf(resourceId);
    }
}
