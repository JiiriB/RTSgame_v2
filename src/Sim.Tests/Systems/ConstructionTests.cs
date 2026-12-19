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
    /// Stavba budov (úkol 4.3): kontrola při zadání (krok 1), cesta bez
    /// odečtení surovin (2), kontrola po příchodu (3), odečtení ceny a průběh
    /// stavby (4), vyklizení plochy, budova v mlze války, determinismus a snapshot.
    /// </summary>
    public class ConstructionTests
    {
        /// <summary>Id kasáren elfů.</summary>
        private const string Barracks = "elves_barracks";

        /// <summary>Levý horní roh plochy kasáren ve většině scénářů.</summary>
        private static readonly TileCoord Site = new TileCoord(60, 50);

        private static GameData Data => TestMaps.Data;

        private static BuildingDef BarracksDef => Data.GetBuilding(Barracks);

        /// <summary>
        /// Postup: při zadání příkazu ani během cesty se suroviny neodečtou;
        /// při zahájení stavby se odečte PŘESNĚ cena budovy. Stavba pak trvá
        /// <c>build_time</c> kroků práce jednoho stavitele, hráč dostane hlášku
        /// o dokončení a stavitel je volný.
        /// </summary>
        [Fact]
        public void Resources_AreDeductedOnlyAtStart_ExactlyTheCost()
        {
            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            Entity builder = world.Builder(30, 51);
            int[] before = Stock(world);

            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, Site));
            Assert.Equal(ConstructPhase.ToSite, builder.Constructor!.Phase);
            Assert.Equal(before, Stock(world));

            simulation.RunUntil(
                () =>
                {
                    if (builder.Constructor.Phase == ConstructPhase.ToSite)
                    {
                        Assert.Equal(before, Stock(world)); // během cesty nic
                    }

                    return builder.Constructor.Phase == ConstructPhase.Building;
                },
                400,
                "stavba začne");

            Assert.Equal(Expected(before, BarracksDef.Cost), Stock(world));
            Building site = Assert.Single(world.Buildings);
            Assert.Equal(Site, site.Origin);

            int ticks = simulation.RunUntil(() => site.IsComplete, BarracksDef.BuildTime + 10, "stavba dokončena");
            Assert.InRange(ticks, BarracksDef.BuildTime - 1, BarracksDef.BuildTime + 2);
            Assert.Contains(world.Notifications, n => n.Kind == NotificationKind.BuildCompleted && n.PlayerId == 0);
            simulation.Run(1);
            Assert.Equal(ConstructPhase.Idle, builder.Constructor.Phase);
            Assert.Equal(Expected(before, BarracksDef.Cost), Stock(world));
        }

        /// <summary>
        /// Krok 1: místo mimo povolený terén, přes ložisko, přes budovu, mimo mapu
        /// a nedostatek surovin → příkaz se odmítne, hráč dostane důvod, nic se
        /// neodečte a stavitel nikam nejde.
        /// </summary>
        [Theory]
        [InlineData("terrain", BuildProblem.ForbiddenTerrain)]
        [InlineData("deposit", BuildProblem.Occupied)]
        [InlineData("building", BuildProblem.Occupied)]
        [InlineData("outside", BuildProblem.OutsideMap)]
        [InlineData("poor", BuildProblem.NotEnoughResources)]
        public void OrderCheck_RejectsBadPlace(string variant, BuildProblem expected)
        {
            MapTextBuilder map = EconomyWorld.Map();
            if (variant == "terrain")
            {
                map.Terrain = (x, y) => x == 61 && y == 52 ? '~' : '.';
            }
            else if (variant == "deposit")
            {
                map.Deposits.Add("tree 62 51");
            }

            Simulation simulation = variant == "poor" ? EconomyWorld.Create(map) : RichMatch(map);
            World world = simulation.World;
            if (variant == "building")
            {
                world.CreateBuilding(0, BarracksDef, new TileCoord(58, 48));
            }

            Entity builder = world.Builder(30, 51);
            TileCoord origin = variant == "outside" ? new TileCoord(EconomyWorld.Size - 2, 50) : Site;
            int[] before = Stock(world);
            var command = new BuildCommand(0, world.CurrentTick, builder.Id, Barracks, origin);

            Assert.Equal(expected, command.Check(world));
            Assert.False(command.IsValid(world));
            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, origin));

            PlayerNotification notice = Assert.Single(world.Notifications);
            Assert.Equal(NotificationKind.CommandRejected, notice.Kind);
            Assert.Equal(expected, notice.Problem);
            Assert.Equal(ConstructPhase.Idle, builder.Constructor!.Phase);
            simulation.Run(50);
            Assert.Equal(before, Stock(world));
            Assert.Equal(variant == "building" ? 1 : 0, world.Buildings.Count);
        }

        /// <summary>
        /// Krok 3: během cesty na plochu vstoupí nepřítel → stavba se nezahájí,
        /// nic se neodečte, hráč dostane hlášku „Stavba nebyla zahájena“
        /// s důvodem a stavitel zůstane stát u místa.
        /// </summary>
        [Fact]
        public void StartCheck_EnemyOnPlot_BuildNotStarted()
        {
            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            Entity builder = world.Builder(30, 51);
            int[] before = Stock(world);

            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, Site));
            simulation.Run(20);
            // Nepřátelský STAVITEL: od úkolu 5.1 by bojovník stavitele napadl
            // (stavitelé útočí jen na příkaz), test ověřuje jen nepřítele na ploše.
            world.CreateUnit(1, Data.GetUnit("undead_builder"), new TileCoord(61, 51).Center);

            PlayerNotification? notice = null;
            simulation.RunUntil(() => (notice = world.Notifications.FirstOrDefault(n => n.Kind == NotificationKind.BuildNotStarted)) != null, 400, "hláška o nezahájení");

            Assert.Equal(BuildProblem.EnemyOnSite, notice!.Problem);
            Assert.StartsWith("Stavba nebyla zahájena", notice.Message, StringComparison.Ordinal);
            AssertStoppedAtSite(world, builder, before);
        }

        /// <summary>
        /// Krok 3: hráč mezitím utratil suroviny jinde (druhý stavitel zahájil
        /// jiná kasárna dřív) → druhá stavba se nezahájí, odečte se jen jedna cena.
        /// Oba příkazy byly při zadání platné – každý zvlášť na kasárna měl.
        /// </summary>
        [Fact]
        public void StartCheck_ResourcesSpentElsewhere_BuildNotStarted()
        {
            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            Entity near = world.Builder(40, 30);
            Entity far = world.Builder(30, 51);
            int[] before = Stock(world);

            simulation.Step(new List<Command>
            {
                new BuildCommand(0, 0, near.Id, Barracks, new TileCoord(44, 30)),
                new BuildCommand(0, 0, far.Id, Barracks, Site),
            });
            Assert.Equal(0, simulation.LastRejectedCommandCount);

            PlayerNotification? notice = null;
            simulation.RunUntil(() => (notice = world.Notifications.FirstOrDefault(n => n.Kind == NotificationKind.BuildNotStarted)) != null, 400, "hláška o nezahájení");

            Assert.Equal(BuildProblem.NotEnoughResources, notice!.Problem);
            Assert.Single(world.Buildings);
            AssertStoppedAtSite(world, far, Expected(before, BarracksDef.Cost));
        }

        /// <summary>
        /// Vlastní i spojenecké jednotky stojící na ploše z ní po zahájení
        /// stavby odejdou na nejbližší volné místo, stavba pak blokuje plochu
        /// a jednotky se do budovy nevracejí (ani po dlouhé době).
        /// </summary>
        [Fact]
        public void OwnAndAlliedUnitsOnPlot_LeaveAndDoNotReturn()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Starts.Add("2 120 10");
            Simulation simulation = EconomyWorld.Create(map, 1, "high", new PlayerSetup(0, "elves"), new PlayerSetup(0, "undead"), new PlayerSetup(1, "undead"));
            World world = simulation.World;
            Assert.True(world.AreAllies(0, 1));
            Entity builder = world.Builder(56, 51);
            Entity own = world.CreateUnit(0, Data.GetUnit("elves_warrior"), new TileCoord(61, 51).Center);
            Entity ally = world.CreateUnit(1, Data.GetUnit("undead_warrior"), new TileCoord(62, 50).Center);

            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, Site));
            Building site = null!;
            simulation.RunUntil(() => world.Buildings.Count == 1 && (site = world.Buildings[0]).State == BuildingState.UnderConstruction, 200, "plocha se vyklidí");

            Assert.True(world.Obstacles.IsBlocked(61, 51));
            for (int tick = 0; tick < 400; tick++)
            {
                simulation.Run(1);
                foreach (Entity unit in new[] { own, ally })
                {
                    Assert.False(BuildPlacement.IsOnPlot(world, unit, site.Origin, site.Width, site.Height), unit.Id + " je v budově");
                    Assert.False(unit.HasHome && site.Covers(TileCoord.FromPosition(unit.Home)), unit.Id + " se chce vrátit do budovy");
                }
            }

            Assert.False(own.HasMoveTarget);
            Assert.False(ally.HasMoveTarget);
        }

        /// <summary>
        /// Se startovními surovinami (normální) kasárna nejdou postavit – chybí
        /// dřevo (hodnoty z dat). Po vytěžení chybějícího dřeva ano.
        /// </summary>
        [Fact]
        public void NormalStart_CannotBuildBarracks_UntilMissingWoodIsGathered()
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("tree 40 44 1000");
            Simulation simulation = EconomyWorld.Create(map);
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(34, 48));
            Entity builder = world.Builder(40, 46);

            int missing = 0;
            foreach (ResourceAmount item in BarracksDef.Cost)
            {
                missing += Math.Max(0, item.Amount - world.Stock(item.ResourceId));
            }

            Assert.True(missing > 0);
            Assert.Equal(BuildProblem.NotEnoughResources, new BuildCommand(0, 0, builder.Id, Barracks, Site).Check(world));

            simulation.Order(tick => new GatherCommand(0, tick, builder.Id, world.Deposits[0].Id));
            simulation.RunUntil(() => world.GetResources(0).CanAfford(BarracksDef.Cost), 3000, "vytěžení chybějícího dřeva");

            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, Site));
            Assert.Equal(ConstructPhase.ToSite, builder.Constructor!.Phase);
            Assert.Equal(GatherPhase.Idle, builder.Gatherer!.Phase);
            simulation.RunUntil(() => world.Buildings.Any(b => b.Type.Id == Barracks && b.IsComplete), BarracksDef.BuildTime + 500, "kasárna postavena");
        }

        /// <summary>
        /// Víc stavitelů stavbu zrychlí: dva stavitelé stavějí 2/3 doby jednoho.
        /// Opuštěnou stavbu dokončí příkaz „pokračuj ve stavbě“; bez stavitele
        /// se stavba nehýbe.
        /// </summary>
        /// <remarks>
        /// Upraveno v úkolu 4.5: dřív lineárně (dva = polovina doby). Teď
        /// klesající přínos 1/n – dva stavitelé odvedou 60 + 30 = 90 jednotek
        /// za krok místo 60, tedy 1,5× rychleji: 3 × doba dvou ≈ 2 × doba jednoho.
        /// Přesné doby pro 1–5 stavitelů hlídá <see cref="ConstructionCrewTests"/>.
        /// </remarks>
        [Fact]
        public void MoreBuilders_BuildFaster_AbandonedSiteCanBeContinued()
        {
            int one = BuildTicks(1);
            int two = BuildTicks(2);
            Assert.InRange(two * 3, (one * 2) - 6, (one * 2) + 6);

            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            Entity builder = world.Builder(58, 51);
            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, Site));
            simulation.RunUntil(() => world.Buildings.Count == 1 && world.Buildings[0].BuildProgress >= 100 * ConstructionSystem.WorkUnitsPerTick, 300, "stavba běží");
            Building site = world.Buildings[0];

            simulation.Order(tick => new MoveCommand(0, tick, builder.Id, new TileCoord(40, 40).Center));
            int frozen = site.BuildProgress;
            simulation.Run(100);
            Assert.Equal(frozen, site.BuildProgress);

            simulation.Order(tick => new ContinueBuildCommand(0, tick, new[] { builder.Id }, site.Id));
            simulation.RunUntil(() => site.IsComplete, BarracksDef.BuildTime + 200, "dokončení opuštěné stavby");
            Assert.False(new ContinueBuildCommand(0, world.CurrentTick, new[] { builder.Id }, site.Id).IsValid(world));
        }

        /// <summary>
        /// Budova je dynamická překážka podle znalosti týmu: vlastní tým ji zná
        /// hned po zablokování plochy, nepřítel ne. Nepřátelská jednotka, jejíž
        /// trasa vede přes budovu, ji změní až v dohledu budovy – a do budovy nevstoupí.
        /// </summary>
        [Fact]
        public void EnemyReroutesOnlyWhenBuildingComesIntoSight()
        {
            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            Entity builder = world.Builder(58, 51);
            simulation.Order(tick => new BuildCommand(0, tick, builder.Id, Barracks, Site));
            simulation.RunUntil(() => world.Buildings.Count == 1 && world.Buildings[0].IsPlaced, 100, "plocha zablokována");
            Building site = world.Buildings[0];
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(0)).Find(site.Id));
            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(1)).Find(site.Id));

            Entity enemy = world.CreateUnit(1, Data.GetUnit("undead_warrior"), new TileCoord(20, 51).Center);
            simulation.Order(tick => new MoveCommand(1, tick, enemy.Id, new TileCoord(100, 51).Center));
            Assert.Contains(enemy.Path, tile => site.Covers(tile)); // trasa přes neznámou budovu

            simulation.RunUntil(() => world.Fog.GetKnowledge(world.TeamOf(1)).Find(site.Id) != null, 400, "nepřítel uvidí budovu");
            Fix sight = enemy.SightRange;
            Assert.True(enemy.Position.X < Fix.FromInt(site.Origin.X) - sight + Fix.FromInt(2), "budovu pozná až v dohledu");
            Assert.DoesNotContain(enemy.Path, tile => site.Covers(tile)); // nová trasa kolem

            simulation.RunUntil(
                () =>
                {
                    Assert.False(site.Covers(TileCoord.FromPosition(enemy.Position)));
                    return !enemy.HasMoveTarget;
                },
                800,
                "nepřítel dojde");
        }

        /// <summary>
        /// Zničená budova v mlze zůstává ve znalosti nepřítele, dokud místo
        /// znovu neuvidí; vlastní tým o zničení ví hned.
        /// </summary>
        [Fact]
        public void DestroyedBuildingInFog_StaysInEnemyKnowledge()
        {
            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            Building barracks = world.CreateBuilding(0, BarracksDef, Site);
            Entity scout = world.CreateUnit(1, Data.GetUnit("undead_warrior"), new TileCoord(55, 51).Center);
            simulation.Run(1);
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(1)).Find(barracks.Id));

            simulation.Order(tick => new MoveCommand(1, tick, scout.Id, new TileCoord(20, 51).Center));
            simulation.RunUntil(() => !scout.HasMoveTarget, 400, "průzkumník odejde");
            world.DestroyBuilding(barracks.Id);

            Assert.Null(world.Fog.GetKnowledge(world.TeamOf(0)).Find(barracks.Id));
            Assert.NotNull(world.Fog.GetKnowledge(world.TeamOf(1)).Find(barracks.Id));

            simulation.Order(tick => new MoveCommand(1, tick, scout.Id, new TileCoord(55, 51).Center));
            simulation.RunUntil(() => world.Fog.GetKnowledge(world.TeamOf(1)).Find(barracks.Id) == null, 400, "nepřítel uvidí prázdné místo");
        }

        /// <summary>
        /// Uložení během cesty na místo i během stavby: hash se nezmění
        /// a obnovená hra pokračuje bit po bitu stejně – stavba začne ve stejném
        /// kroku, odečte se stejně a skončí ve stejném kroku.
        /// </summary>
        [Theory]
        [InlineData(ConstructPhase.ToSite)]
        [InlineData(ConstructPhase.Building)]
        public void Snapshot_DuringWalkAndConstruction_ContinuesIdentically(ConstructPhase saveIn)
        {
            Simulation simulation = BusyConstruction(seed: 3);
            Entity builder = simulation.World.Entities.First(e => e.Constructor != null && e.Constructor.Phase != ConstructPhase.Idle);
            simulation.RunUntil(
                () => builder.Constructor!.Phase == saveIn && (saveIn == ConstructPhase.ToSite || simulation.World.Buildings.Any(b => b.BuildProgress > 50)),
                600,
                "fáze " + saveIn);

            World loaded = BuildingTests.RoundTrip(simulation.World);
            Assert.Equal(simulation.World.ComputeHash(), loaded.ComputeHash());
            var restored = new Simulation(loaded);
            for (int tick = 0; tick < 900; tick++)
            {
                simulation.Run(1);
                restored.Run(1);
                if (simulation.TryGetDesyncCheckHash(out ulong expected))
                {
                    Assert.True(restored.TryGetDesyncCheckHash(out ulong actual));
                    Assert.Equal(expected, actual);
                }
            }

            Assert.Contains(simulation.World.Buildings, b => b.Type.Id == Barracks && b.IsComplete);
            Assert.Equal(Stock(simulation.World), Stock(restored.World));
        }

        /// <summary>
        /// DETERMINISMUS: dvě simulace se stejným seedem a příkazy (stavba se
        /// dvěma staviteli, vyklízení plochy, těžba) mají po 1 200 krocích
        /// v každém kontrolním kroku stejný hash.
        /// </summary>
        [Fact]
        public void Construction_IsDeterministic()
        {
            Simulation a = BusyConstruction(seed: 11);
            Simulation b = BusyConstruction(seed: 11);
            for (int tick = 0; tick < 1200; tick++)
            {
                a.Run(1);
                b.Run(1);
                if (a.TryGetDesyncCheckHash(out ulong hashA))
                {
                    Assert.True(b.TryGetDesyncCheckHash(out ulong hashB));
                    Assert.Equal(hashA, hashB);
                }
            }

            Assert.Contains(a.World.Buildings, building => building.Type.Id == Barracks && building.IsComplete);
        }

        /// <summary>Kolik kroků trvá stavba kasáren <paramref name="builders"/> staviteli (od zahájení po dokončení).</summary>
        private static int BuildTicks(int builders)
        {
            Simulation simulation = RichMatch(EconomyWorld.Map());
            World world = simulation.World;
            var ids = new List<EntityId>();
            for (int i = 0; i < builders; i++)
            {
                ids.Add(world.Builder(58, 50 + (2 * i)).Id);
            }

            simulation.Order(tick => new BuildCommand(0, tick, ids, Barracks, Site));
            simulation.RunUntil(() => world.Buildings.Count == 1 && world.Buildings[0].IsPlaced, 200, "zahájení");
            Building site = world.Buildings[0];
            return simulation.RunUntil(() => site.IsComplete, BarracksDef.BuildTime * 2, "dokončení");
        }

        /// <summary>
        /// Rušný zápas: dva stavitelé staví kasárna (jeden zdálky), na ploše stojí
        /// vlastní válečník, další stavitel těží zlato do hlavní budovy.
        /// </summary>
        private static Simulation BusyConstruction(ulong seed)
        {
            MapTextBuilder map = EconomyWorld.Map();
            map.Deposits.Add("gold_mine_large 40 40");
            Simulation simulation = EconomyWorld.Create(map, seed, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
            World world = simulation.World;
            world.CreateBuilding(0, EconomyWorld.ElfMain, new TileCoord(34, 48));
            Entity first = world.Builder(30, 60);
            Entity second = world.Builder(50, 56);
            Entity miner = world.Builder(44, 41);
            world.CreateUnit(0, Data.GetUnit("elves_warrior"), new TileCoord(61, 51).Center);

            simulation.Step(new List<Command>
            {
                new BuildCommand(0, 0, new[] { first.Id, second.Id }, Barracks, Site),
                new GatherCommand(0, 0, miner.Id, world.Deposits[0].Id),
            });
            return simulation;
        }

        /// <summary>Zápas s vysokými startovními surovinami (na kasárna stačí, na dvoje ne).</summary>
        private static Simulation RichMatch(MapTextBuilder map)
        {
            return EconomyWorld.Create(map, 1, "high", new PlayerSetup(0, "elves"), new PlayerSetup(1, "undead"));
        }

        /// <summary>Stavitel zůstal stát u místa bez úkolu, žádná stavba nevznikla navíc, zásoby = <paramref name="expected"/>.</summary>
        private static void AssertStoppedAtSite(World world, Entity builder, int[] expected)
        {
            Assert.Equal(ConstructPhase.Idle, builder.Constructor!.Phase);
            Assert.False(builder.HasMoveTarget);
            TileCoord tile = TileCoord.FromPosition(builder.Position);
            Assert.InRange(tile.X, Site.X - 1, Site.X + BarracksDef.Width);
            Assert.InRange(tile.Y, Site.Y - 1, Site.Y + BarracksDef.Height);
            Assert.DoesNotContain(world.Buildings, b => b.Origin == Site);
            Assert.Equal(expected, Stock(world));
        }

        /// <summary>Zásoby hráče 0 v pořadí sady rasy.</summary>
        private static int[] Stock(World world) => world.GetResources(0).Amounts.ToArray();

        /// <summary>Zásoby po odečtení ceny.</summary>
        private static int[] Expected(int[] before, IReadOnlyList<ResourceAmount> cost)
        {
            int[] result = (int[])before.Clone();
            IReadOnlyList<string> ids = Data.GetRace("elves").Resources;
            foreach (ResourceAmount item in cost)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    if (ids[i] == item.ResourceId)
                    {
                        result[i] -= item.Amount;
                    }
                }
            }

            return result;
        }
    }
}
