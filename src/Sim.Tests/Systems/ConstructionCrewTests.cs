using System;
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
    /// Víc stavitelů na jedné stavbě (úkol 4.5): nejvýš 5 stavitelů, klesající
    /// přínos 60 / 30 / 20 / 15 / 12 jednotek práce za krok, čekání u stavby
    /// a nástup nejbližšího čekajícího, zničení rozestavěné budovy,
    /// determinismus a uložení hry během čekání.
    /// </summary>
    public class ConstructionCrewTests
    {
        /// <summary>Id kasáren elfů (3 × 3).</summary>
        private const string Barracks = "elves_barracks";

        /// <summary>Levý horní roh plochy kasáren: dlaždice 60–62 × 50–52, okolí 59–63 × 49–53.</summary>
        private static readonly TileCoord Site = new TileCoord(60, 50);

        /// <summary>Pět dlaždic horní řady okolí stavby – tam stojí pět stavějících.</summary>
        private static readonly TileCoord[] TopRow =
        {
            new TileCoord(59, 49), new TileCoord(60, 49), new TileCoord(61, 49), new TileCoord(62, 49), new TileCoord(63, 49),
        };

        /// <summary>Krok scénáře, ve kterém jeden stavějící odejde (stavba pěti trvá ~263 kroků).</summary>
        private const int LeaveTick = 100;

        private static BuildingDef BarracksDef => TestMaps.Data.GetBuilding(Barracks);

        /// <summary>
        /// Přesný přínos 1 až 5 stavitelů v jednotkách 1/60 kroku: 60, 60 + 30,
        /// 60 + 30 + 20… Ověřuje, že výpočet je celočíselný, bez zaokrouhlení,
        /// a že nad limit (6 stavitelů) se nic nepřidá.
        /// </summary>
        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 60)]
        [InlineData(2, 90)]
        [InlineData(3, 110)]
        [InlineData(4, 125)]
        [InlineData(5, 137)]
        [InlineData(6, 137)]
        public void WorkPerTick_IsHarmonicInSixtieths(int builders, int expected)
        {
            Assert.Equal(expected, ConstructionSystem.WorkPerTick(builders, TestMaps.Data.Match.MaxBuildersPerSite));
        }

        /// <summary>
        /// 1 až 5 stavitelů u stavby: v každém kroku přibude PŘESNĚ součet
        /// 60 / 30 / 20 / 15 / 12 a stavba skončí přesně za ⌈zbývající práce / přínos⌉
        /// kroků. Pět stavitelů je tak 137 / 60 ≈ 2,28× rychlejších než jeden.
        /// Důležité: rychlost stavby je herní balanc – chyba o jeden krok by
        /// se v zápase sčítala.
        /// </summary>
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void BuildDuration_FollowsHarmonicSum(int count)
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            List<Entity> crew = TopRow.Take(count).Select(tile => world.Builder(tile.X, tile.Y)).ToList();
            Building site = StartCrew(simulation, crew);

            int perTick = ConstructionSystem.WorkPerTick(count, world.MaxBuildersPerSite);
            int remaining = site.RequiredWork - site.BuildProgress;
            int expectedTicks = (remaining + perTick - 1) / perTick;
            int ticks = 0;
            while (!site.IsComplete)
            {
                int before = site.BuildProgress;
                simulation.Run(1);
                ticks++;
                Assert.Equal(Math.Min(site.RequiredWork, before + perTick), site.BuildProgress);
                Assert.True(ticks <= expectedTicks, "stavba trvá déle, než odpovídá výpočtu");
            }

            Assert.Equal(expectedTicks, ticks);
            Assert.Equal(BarracksDef.BuildTime * ConstructionSystem.WorkUnitsPerTick, site.RequiredWork);
        }

        /// <summary>
        /// Šest stavitelů: staví pět (přínos 137, ne víc), šestý čeká u stavby
        /// a nestaví. Když jeden z pěti odejde, nastoupí NEJBLIŽŠÍ čekající
        /// (ne ten s nižším ID) – ve stejném kroku dostane místo, od dalšího staví.
        /// </summary>
        [Fact]
        public void SixthBuilderWaits_NearestWaitingTakesFreedSlot()
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            List<Entity> crew = TopRow.Select(tile => world.Builder(tile.X, tile.Y)).ToList();
            Entity farWaiter = world.Builder(59, 53);  // roh: (−2, +2) od středu → 8
            Entity nearWaiter = world.Builder(61, 53); // střed spodní řady: (0, +2) → 4
            Assert.True(farWaiter.Id.Value < nearWaiter.Id.Value);
            crew.Add(farWaiter);
            crew.Add(nearWaiter);
            Building site = StartCrew(simulation, crew.Take(5).ToList(), crew);

            Assert.Equal(ConstructPhase.Waiting, farWaiter.Constructor!.Phase);
            Assert.Equal(ConstructPhase.Waiting, nearWaiter.Constructor!.Phase);
            for (int tick = 0; tick < 50; tick++)
            {
                int before = site.BuildProgress;
                simulation.Run(1);
                Assert.Equal(before + 137, site.BuildProgress);
                Assert.Equal(5, crew.Count(b => b.Constructor!.Phase == ConstructPhase.Building));
                Assert.False(nearWaiter.HasMoveTarget); // čekající stojí
            }

            simulation.Order(tick => new MoveCommand(0, tick, crew[0].Id, new TileCoord(40, 40).Center));
            Assert.Equal(ConstructPhase.Building, nearWaiter.Constructor.Phase);
            Assert.Equal(ConstructPhase.Waiting, farWaiter.Constructor.Phase);

            int progress = site.BuildProgress;
            simulation.Run(1);
            Assert.Equal(progress + 137, site.BuildProgress);
        }

        /// <summary>
        /// Dva čekající stejně daleko od středu stavby (vlevo a vpravo): místo
        /// dostane ten s NIŽŠÍM <c>EntityId</c> – deterministické rozhodnutí shody.
        /// </summary>
        [Fact]
        public void EquallyNearWaiters_LowerIdTakesSlot()
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            List<Entity> crew = TopRow.Select(tile => world.Builder(tile.X, tile.Y)).ToList();
            Entity left = world.Builder(59, 51);  // (−2, 0) od středu
            Entity right = world.Builder(63, 51); // (+2, 0)
            StartCrew(simulation, crew, crew.Concat(new[] { left, right }).ToList());

            simulation.Order(tick => new MoveCommand(0, tick, crew[2].Id, new TileCoord(61, 30).Center));
            Entity lower = left.Id.Value < right.Id.Value ? left : right;
            Entity higher = lower == left ? right : left;
            Assert.Equal(ConstructPhase.Building, lower.Constructor!.Phase);
            Assert.Equal(ConstructPhase.Waiting, higher.Constructor!.Phase);
        }

        /// <summary>
        /// Pořadí příchodu nemá vliv: tři stavitelé vytvoření (tedy s ID) v opačném
        /// pořadí a jeden přidaný až později příkazem „pokračuj“ – stavba skončí
        /// ve stejném kroku a po celou dobu se stejnými počty přibývá stejně.
        /// Přínos závisí jen na počtu stavitelů, ne na tom, kdo je „první“.
        /// </summary>
        [Fact]
        public void ArrivalOrder_DoesNotChangeResult()
        {
            int Run(bool reversed)
            {
                Simulation simulation = RichMatch();
                World world = simulation.World;
                TileCoord[] tiles = reversed ? TopRow.Take(3).Reverse().ToArray() : TopRow.Take(3).ToArray();
                List<Entity> crew = tiles.Select(tile => world.Builder(tile.X, tile.Y)).ToList();
                Entity late = world.Builder(61, 60);
                Building site = StartCrew(simulation, crew);
                simulation.Run(100);
                simulation.Order(tick => new ContinueBuildCommand(0, tick, new[] { late.Id }, site.Id));
                return simulation.RunUntil(() => site.IsComplete, BarracksDef.BuildTime, "dokončení");
            }

            Assert.Equal(Run(reversed: false), Run(reversed: true));
        }

        /// <summary>
        /// Zničení rozestavěné budovy (základy i téměř hotová stavba) nevrací
        /// ŽÁDNÉ suroviny a všichni stavitelé u stavby – stavějící i čekající –
        /// zůstanou stát na místě bez úkolu (rozhodnuto 12/2026).
        /// </summary>
        [Theory]
        [InlineData("foundation")]
        [InlineData("almostDone")]
        public void DestroyedConstruction_RefundsNothing_BuildersStandStill(string when)
        {
            Simulation simulation = RichMatch();
            World world = simulation.World;
            List<Entity> crew = TopRow.Select(tile => world.Builder(tile.X, tile.Y)).ToList();
            crew.Add(world.Builder(61, 53)); // šestý – čeká
            if (when == "foundation")
            {
                // Vlastní bojovník na ploše drží stavbu ve fázi základů, dokud neodejde.
                world.CreateUnit(0, TestMaps.Data.GetUnit("elves_warrior"), new TileCoord(61, 51).Center);
            }

            int[] before = Stock(world);
            simulation.Order(tick => new BuildCommand(0, tick, crew.Select(b => b.Id).ToList(), Barracks, Site));
            Building site = Assert.Single(world.Buildings);
            if (when == "foundation")
            {
                Assert.Equal(BuildingState.Foundation, site.State);
            }
            else
            {
                simulation.RunUntil(() => site.BuildProgress >= site.RequiredWork - (3 * 137), BarracksDef.BuildTime, "téměř hotovo");
                Assert.False(site.IsComplete);
            }

            Assert.Contains(crew, b => b.Constructor!.Phase == ConstructPhase.Waiting);
            int[] paid = Stock(world);
            Assert.NotEqual(before, paid);
            FixVec2[] positions = crew.Select(b => b.Position).ToArray();

            world.DestroyBuilding(site.Id);
            Assert.Equal(paid, Stock(world));
            for (int i = 0; i < crew.Count; i++)
            {
                Assert.Equal(ConstructPhase.Idle, crew[i].Constructor!.Phase);
                Assert.False(crew[i].HasMoveTarget);
                Assert.Equal(positions[i], crew[i].Position);
            }

            simulation.Run(100);
            Assert.Equal(paid, Stock(world));
            Assert.Empty(world.Buildings);
            Assert.All(crew, b => Assert.Equal(ConstructPhase.Idle, b.Constructor!.Phase));
        }

        /// <summary>
        /// Uložení hry, když pět stavitelů staví a dva čekají: hash se nezmění
        /// a obnovená hra pokračuje bit po bitu stejně (včetně nástupu čekajícího
        /// po odchodu stavějícího a dokončení stavby).
        /// </summary>
        [Fact]
        public void Snapshot_WhileWaitingAtSite_ContinuesIdentically()
        {
            Simulation simulation = BusyCrew(seed: 4, out EntityId leaving);
            simulation.Run(20);
            Assert.Equal(2, simulation.World.Entities.Count(e => e.Constructor?.Phase == ConstructPhase.Waiting));

            World loaded = BuildingTests.RoundTrip(simulation.World);
            Assert.Equal(simulation.World.ComputeHash(), loaded.ComputeHash());
            var restored = new Simulation(loaded);
            for (int tick = 0; tick < 1100; tick++)
            {
                StepBoth(simulation, restored, tick, leaving);
                if (simulation.TryGetDesyncCheckHash(out ulong expected))
                {
                    Assert.True(restored.TryGetDesyncCheckHash(out ulong actual));
                    Assert.Equal(expected, actual);
                }
            }

            Assert.Equal(simulation.World.ComputeHash(), restored.World.ComputeHash());
            Assert.Contains(restored.World.Buildings, b => b.Type.Id == Barracks && b.IsComplete);
        }

        /// <summary>
        /// DETERMINISMUS: dvě simulace se stejným seedem a příkazy (sedm stavitelů,
        /// čekání, odchod stavějícího, nástup čekajícího) mají po 1 200 krocích
        /// v každém kontrolním kroku stejný hash.
        /// </summary>
        [Fact]
        public void Crew_IsDeterministic()
        {
            Simulation a = BusyCrew(seed: 8, out EntityId leaving);
            Simulation b = BusyCrew(seed: 8, out _);
            for (int tick = 0; tick < 1200; tick++)
            {
                StepBoth(a, b, tick, leaving);
                if (a.TryGetDesyncCheckHash(out ulong hashA))
                {
                    Assert.True(b.TryGetDesyncCheckHash(out ulong hashB));
                    Assert.Equal(hashA, hashB);
                }
            }

            Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
            Assert.Contains(a.World.Buildings, building => building.Type.Id == Barracks && building.IsComplete);
        }

        /// <summary>
        /// Sedm stavitelů dostane příkaz ke stavbě (pět bude stavět, dva čekat).
        /// <paramref name="leaving"/> = stavějící, který později odejde (<see cref="StepBoth"/>).
        /// </summary>
        private static Simulation BusyCrew(ulong seed, out EntityId leaving)
        {
            Simulation simulation = EconomyWorld.Create(EconomyWorld.Map(), seed, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
            World world = simulation.World;
            List<Entity> crew = TopRow.Select(tile => world.Builder(tile.X, tile.Y)).ToList();
            crew.Add(world.Builder(59, 53));
            crew.Add(world.Builder(63, 53));
            EntityId[] ids = crew.Select(b => b.Id).ToArray();
            simulation.Order(tick => new BuildCommand(0, tick, ids, Barracks, Site));
            leaving = ids[1];
            return simulation;
        }

        /// <summary>
        /// Jeden krok obou simulací se stejnými příkazy: v kroku <paramref name="tick"/> = <see cref="LeaveTick"/>
        /// odejde stavějící <paramref name="leaving"/> (místo převezme čekající).
        /// </summary>
        private static void StepBoth(Simulation a, Simulation b, int tick, EntityId leaving)
        {
            if (tick == LeaveTick)
            {
                EntityId id = leaving;
                a.Order(t => new MoveCommand(0, t, id, new TileCoord(60, 30).Center));
                b.Order(t => new MoveCommand(0, t, id, new TileCoord(60, 30).Center));
                Assert.Equal(1, a.World.Entities.Count(e => e.Constructor?.Phase == ConstructPhase.Waiting));
            }
            else
            {
                a.Run(1);
                b.Run(1);
            }
        }

        /// <summary>
        /// Zadá stavbu všem z <paramref name="ordered"/> (výchozí <paramref name="workers"/>)
        /// a krokuje, dokud plocha neblokuje a všichni z <paramref name="workers"/> nestaví.
        /// </summary>
        private static Building StartCrew(Simulation simulation, List<Entity> workers, List<Entity>? ordered = null)
        {
            World world = simulation.World;
            List<EntityId> ids = (ordered ?? workers).Select(b => b.Id).ToList();
            simulation.Order(tick => new BuildCommand(0, tick, ids, Barracks, Site));
            simulation.RunUntil(
                () => world.Buildings.Count == 1 && world.Buildings[0].IsPlaced && workers.All(b => b.Constructor!.Phase == ConstructPhase.Building),
                100,
                "všichni staví");
            return world.Buildings[0];
        }

        /// <summary>Zápas s vysokými startovními surovinami (na kasárna stačí).</summary>
        private static Simulation RichMatch()
        {
            return EconomyWorld.Create(EconomyWorld.Map(), 1, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
        }

        /// <summary>Zásoby hráče 0 v pořadí sady rasy.</summary>
        private static int[] Stock(World world) => world.GetResources(0).Amounts.ToArray();
    }
}
