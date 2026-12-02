using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy pohybu a kolizí (úkol 3.2): MoveCommand pro skupiny, sledování
    /// cesty (A* i flow field), kolize s terénem, odpuzování jednotek
    /// a determinismus celého pohybu.
    /// </summary>
    public class MovementTests
    {
        /// <summary>Počet jednotek v hlavním testu (zadání úkolu 3.2).</summary>
        private const int CrowdSize = 200;

        /// <summary>
        /// Jak daleko od cíle smí skončit jednotka davu (v dlaždicích). 200 jednotek
        /// o poloměru ½ zabere nejhustěji kruh o poloměru ~7,9 dlaždice (s mezerou
        /// mezi místy). Test měří v okamžiku, kdy už nikdo nemá rozkaz – odsunuté
        /// jednotky se v tu chvíli ještě mohou vracet na stanoviště. Naměřené
        /// maximum (12/2026, cílová místa až u cíle – pravidla 3.6–3.10): 15,6 na
        /// mapě 2p a 16,3 za mezerou široké 3; tolerance = maximum + rezerva.
        /// (Po dokončení návratů je maximum jen ~8,9 – tools/Benchmark arrival.)
        /// Start je od cíle přes 200 dlaždic (u mezery 70), takže tolerance
        /// bezpečně odliší „došel“ od „uvízl cestou“.
        /// </summary>
        private const int CrowdArrivalRadiusTiles = 18;

        private static readonly IReadOnlyList<Command> NoCommands = Array.Empty<Command>();

        private static UnitDef Warrior => TestMaps.Data.GetUnit("elves_warrior");

        /// <summary>
        /// HLAVNÍ TEST ÚKOLU: 200 jednotek přejde testovací mapu pro 2 hráče
        /// z jednoho startu na druhý – přes řeku (jen po brodech), kolem skal.
        /// Ověřuje:
        /// 1) v ŽÁDNÉM kroku nestojí žádná jednotka na neprůchozí dlaždici,
        /// 2) všechny jednotky dorazí (nikdo neuvízne, nikdo se nestrká donekonečna),
        /// 3) všechny skončí blízko cíle (opravdu přešly řeku),
        /// 4) druhý běh se stejným vstupem má v každém kroku stejný hash.
        ///
        /// Proč je to důležité: pohyb davu je místo, kde se nejsnáz rozbije
        /// determinismus (kolize závisí na pořadí) i chování (zaseknutí u zdi,
        /// vytlačení do skály). Kdyby byl hash jiný, multiplayer by se rozešel
        /// při prvním větším přesunu armády.
        /// </summary>
        [Fact]
        public void Crowd200_CrossesTwoPlayerMap_NobodyStuck_Deterministic()
        {
            const int MaxTicks = 3000;
            Map map = MapLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), TestMaps.Data);
            FixVec2 target = map.StartPositions[1].Center;

            List<ulong> first = RunCrowd(map, map.StartPositions[0], target, MaxTicks, out World world, out int ticks);
            List<ulong> second = RunCrowd(map, map.StartPositions[0], target, MaxTicks, out _, out _);

            Assert.True(ticks < MaxTicks, $"Jednotky nedorazily ani za {MaxTicks} kroků.");
            AssertAllNear(world, target, CrowdArrivalRadiusTiles);
            Assert.Empty(world.MoveGroups); // skupina se po příchodu všech smaže
            Assert.Equal(first, second);
        }

        /// <summary>
        /// 200 jednotek projde úzkou mezerou (3 dlaždice) ve zdi přes celou mapu.
        /// Úzké místo je klasická past: dav se u vstupu natlačí, jednotky jsou
        /// tlačeny do zdi a do rohů. Ověřuje, že kolize s terénem nikoho
        /// nepustí do zdi a že se dav mezerou nakonec protlačí celý.
        /// </summary>
        [Fact]
        public void Crowd200_SqueezesThroughNarrowGap()
        {
            const int MaxTicks = 3000;
            const int WallX = 60;
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, Map.MinSideTiles)
            {
                Terrain = (x, y) => (x == WallX || x == WallX + 1) && (y < 62 || y > 64) ? '#' : '.',
            }.Build());
            FixVec2 target = new TileCoord(100, 63).Center;

            RunCrowd(map, new TileCoord(30, 63), target, MaxTicks, out World world, out int ticks);

            Assert.True(ticks < MaxTicks, $"Dav neprošel mezerou ani za {MaxTicks} kroků.");
            AssertAllNear(world, target, CrowdArrivalRadiusTiles);
            foreach (Entity unit in world.Entities)
            {
                Assert.True(unit.Position.X > Fix.FromInt(WallX + 2), $"Jednotka {unit.Id} zůstala před zdí na {unit.Position}.");
            }
        }

        /// <summary>
        /// Jedna jednotka obejde zeď (A*), nikdy nevstoupí na neprůchozí
        /// dlaždici a skončí PŘESNĚ v cíli.
        /// </summary>
        [Fact]
        public void SingleUnit_WalksAroundWall_AndEndsExactlyAtTarget()
        {
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, Map.MinSideTiles)
            {
                // Svislá zeď x = 20 od y = 0 do y = 40 – cesta musí vést pod ní.
                Terrain = (x, y) => x == 20 && y <= 40 ? '#' : '.',
            }.Build());
            var simulation = new Simulation(1, map);
            Entity unit = simulation.World.CreateUnit(0, Warrior, new TileCoord(10, 10).Center);
            var target = new FixVec2(Fix.FromRaw(30 * 1024 + 123), Fix.FromRaw(10 * 1024 + 777));

            simulation.Step(new[] { new MoveCommand(0, 0, unit.Id, target) });
            Assert.Equal(MoveMode.Path, unit.MoveMode);

            RunUntilIdle(simulation, 2000);
            Assert.Equal(target, unit.Position);
        }

        /// <summary>
        /// Velká skupina dostane jeden společný flow field (jedna skupina pohybu
        /// pro všechny), malá skupina A* pro každou jednotku. Po příchodu všech
        /// se skupina smaže – flow fieldy se nehromadí v paměti.
        /// </summary>
        [Fact]
        public void LargeGroupSharesFlowField_SmallGroupUsesAStar()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            List<Entity> large = SpawnCrowd(simulation.World, 0, new TileCoord(20, 20), 10);
            List<Entity> small = SpawnCrowd(simulation.World, 0, new TileCoord(20, 60), 3);

            simulation.Step(new Command[]
            {
                new MoveCommand(0, 0, Ids(large), new TileCoord(60, 20).Center),
                new MoveCommand(0, 0, Ids(small), new TileCoord(60, 60).Center),
            });

            MoveGroup group = Assert.Single(simulation.World.MoveGroups);
            foreach (Entity unit in large)
            {
                Assert.Equal(MoveMode.FlowField, unit.MoveMode);
                Assert.Equal(group.Id, unit.MoveGroupId);
                Assert.Equal(large[0].MoveOrderId, unit.MoveOrderId);
            }

            foreach (Entity unit in small)
            {
                Assert.Equal(MoveMode.Path, unit.MoveMode);
                Assert.NotEmpty(unit.Path);
            }

            RunUntilIdle(simulation, 2000);
            Assert.Empty(simulation.World.MoveGroups);
        }

        /// <summary>
        /// Dvě jednotky na PŘESNĚ stejném místě se rozestoupí (směr se odvodí
        /// z jejich ID – nulový vektor směr nemá) a rozestoupí se SYMETRICKY:
        /// součet jejich pozic (= dvojnásobek středu) se nezmění ani o 1/1024.
        /// Symetrie je důkaz, že odpuzování nezávisí na pořadí zpracování.
        /// </summary>
        [Fact]
        public void CoincidentUnits_SeparateSymmetrically()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            FixVec2 spot = new TileCoord(50, 50).Center;
            Entity a = simulation.World.CreateTestUnit(0, spot, Fix.One);
            Entity b = simulation.World.CreateTestUnit(1, spot, Fix.One);

            for (int i = 0; i < 30; i++)
            {
                simulation.Step(NoCommands);
            }

            Fix minDistance = a.CollisionRadius + b.CollisionRadius;
            Fix tolerance = Fix.FromFraction(1, 20);
            Assert.True(FixVec2.Distance(a.Position, b.Position) >= minDistance - tolerance, $"Jednotky se nerozestoupily: {a.Position} a {b.Position}.");
            Assert.Equal(spot + spot, a.Position + b.Position);
        }

        /// <summary>
        /// Odpuzování nikoho nevytlačí do skály: jednotka těsně u zdi, do které
        /// tlačí pět dalších z volné strany, zůstane na průchozí dlaždici.
        /// </summary>
        [Fact]
        public void Separation_NeverPushesUnitIntoBlockedTile()
        {
            const int WallX = 10;
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, Map.MinSideTiles)
            {
                Terrain = (x, y) => x == WallX ? '#' : '.',
            }.Build());
            var simulation = new Simulation(1, map);
            Fix y = Fix.FromInt(20) + Fix.Half;
            Entity nearWall = simulation.World.CreateTestUnit(0, new FixVec2(Fix.FromInt(WallX) - Fix.FromFraction(1, 20), y), Fix.One);
            for (int i = 0; i < 5; i++)
            {
                simulation.World.CreateTestUnit(0, new FixVec2(Fix.FromInt(WallX) - Fix.FromFraction(2 + i, 10), y + Fix.FromFraction(i - 2, 10)), Fix.One);
            }

            for (int tick = 0; tick < 50; tick++)
            {
                simulation.Step(NoCommands);
                AssertNobodyOnImpassableTile(simulation.World);
            }

            Assert.True(nearWall.Position.X < Fix.FromInt(WallX), $"Jednotka byla vytlačena za zeď: {nearWall.Position}.");
        }

        /// <summary>
        /// Letec letí přímo (bez hledání cesty) i přes neprůchozí terén
        /// a má vlastní vrstvu kolizí: nestrčí do pozemní jednotky stojící
        /// na stejném místě a ta nestrčí do něj.
        /// </summary>
        [Fact]
        public void AirUnit_FliesStraightOverRocks_AndIgnoresGroundUnits()
        {
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, Map.MinSideTiles)
            {
                Terrain = (x, y) => x >= 20 && x < 30 ? '#' : '.',
            }.Build());
            var simulation = new Simulation(1, map);
            FixVec2 start = new TileCoord(10, 10).Center;
            Entity flyer = simulation.World.CreateEntity(0, start, Fix.Half, TestUnits.Air, TestUnits.DefaultRadius);
            Entity walker = simulation.World.CreateTestUnit(1, start, Fix.One);
            FixVec2 target = new TileCoord(40, 10).Center;

            simulation.Step(new[] { new MoveCommand(0, 0, flyer.Id, target) });
            Assert.Equal(MoveMode.Direct, flyer.MoveMode);

            bool flewOverRocks = false;
            for (int tick = 0; tick < 200 && flyer.HasMoveTarget; tick++)
            {
                Assert.Equal(start.Y, flyer.Position.Y); // přímá čára, žádná objížďka
                flewOverRocks |= !map.IsPassable(TestUnits.Ground, flyer.Position.X.FloorToInt(), flyer.Position.Y.FloorToInt());
                simulation.Step(NoCommands);
            }

            Assert.Equal(target, flyer.Position);
            Assert.True(flewOverRocks, "Letec měl letět přes skály.");
            Assert.Equal(start, walker.Position); // pozemní jednotky se letec nedotkl
        }

        /// <summary>
        /// Rychlost se násobí podle terénu pod jednotkou (CLAUDE.md, sekce 4):
        /// pozemní jednotka v mělké vodě jde 50 % rychlosti, na souši 100 %.
        /// Pohyb podél osy X z dlaždice do dlaždice je přesný (směr (1; 0)),
        /// takže jde porovnat na 1/1024 přesně.
        /// </summary>
        [Fact]
        public void GroundUnitInShallowWater_MovesAtHalfSpeed()
        {
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, Map.MinSideTiles)
            {
                Terrain = (x, y) => y >= 40 ? '~' : '.',
            }.Build());
            var simulation = new Simulation(1, map);
            Fix speed = Fix.FromFraction(1, 2);
            Entity onLand = simulation.World.CreateTestUnit(0, new TileCoord(10, 20).Center, speed);
            Entity inWater = simulation.World.CreateTestUnit(0, new TileCoord(10, 60).Center, speed);

            simulation.Step(new Command[]
            {
                new MoveCommand(0, 0, onLand.Id, new TileCoord(30, 20).Center),
                new MoveCommand(0, 0, inWater.Id, new TileCoord(30, 60).Center),
            });

            Assert.Equal(new TileCoord(10, 20).Center + new FixVec2(speed, Fix.Zero), onLand.Position);
            Assert.Equal(new TileCoord(10, 60).Center + new FixVec2(speed / 2, Fix.Zero), inWater.Position);
        }

        /// <summary>
        /// Cíl uprostřed skály je nedosažitelný: jednotka dojde na střed
        /// nejbližší dosažitelné dlaždice (stejné, jakou najde Pathfinder)
        /// a tam zastaví – nezůstane věčně tlačit do skály.
        /// </summary>
        [Fact]
        public void UnreachableTarget_UnitStopsOnNearestReachableTile()
        {
            Map map = TestMaps.Parse(new MapTextBuilder(Map.MinSideTiles, Map.MinSideTiles)
            {
                Terrain = (x, y) => x >= 40 && x <= 48 && y >= 40 && y <= 48 ? '#' : '.',
            }.Build());
            var simulation = new Simulation(1, map);
            Entity unit = simulation.World.CreateTestUnit(0, new TileCoord(10, 44).Center, Fix.Half);
            var requested = new TileCoord(44, 44);

            simulation.Step(new[] { new MoveCommand(0, 0, unit.Id, requested.Center) });
            RunUntilIdle(simulation, 1000);

            TileCoord expected = new Pathfinder(map).FindPath(TestUnits.Ground, new TileCoord(10, 44), requested).Goal;
            Assert.NotEqual(requested, expected);
            Assert.Equal(expected.Center, unit.Position);
        }

        /// <summary>
        /// Validace MoveCommand: prázdný nebo příliš dlouhý seznam a seznam
        /// bez jediné vlastní jednotky se odmítnou. Seznam s cizími, neexistujícími
        /// a zdvojenými ID projde – pohnou se jen vlastní jednotky (každá jednou).
        /// </summary>
        [Fact]
        public void MoveCommand_ValidatesUnitList()
        {
            var simulation = new Simulation(1, TestMaps.OpenLand);
            World world = simulation.World;
            Entity own = world.CreateTestUnit(0, new TileCoord(5, 5).Center, Fix.One);
            Entity foreign = world.CreateTestUnit(1, new TileCoord(8, 5).Center, Fix.One);
            FixVec2 target = new TileCoord(20, 20).Center;

            var tooMany = new EntityId[MoveCommand.MaxUnits + 1];
            Array.Fill(tooMany, own.Id);

            Assert.False(new MoveCommand(0, 0, Array.Empty<EntityId>(), target).IsValid(world));
            Assert.False(new MoveCommand(0, 0, tooMany, target).IsValid(world));
            Assert.False(new MoveCommand(0, 0, new[] { foreign.Id, new EntityId(99) }, target).IsValid(world));

            var mixed = new MoveCommand(0, 0, new[] { foreign.Id, own.Id, new EntityId(99), own.Id }, target);
            Assert.True(mixed.IsValid(world));
            simulation.Step(new[] { mixed });

            Assert.True(own.HasMoveTarget);
            Assert.False(foreign.HasMoveTarget);
        }

        /// <summary>
        /// Uložení a načtení UPROSTŘED přesunu: rozjetá skupina s flow fieldem
        /// i jednotky s vlastní cestou A*. Hash po načtení sedí a obě simulace
        /// pak běží krok po kroku stejně.
        ///
        /// Proč je to důležité: flow field se do snapshotu neukládá (je to
        /// odvozená data), po načtení se spočítá znovu. Kdyby nový výpočet dal
        /// jiný směr byť na jediné dlaždici, simulace by se rozešla – hash hned
        /// po načtení by to neodhalil, pokračování ano.
        /// </summary>
        [Fact]
        public void SnapshotMidMove_ContinuesIdentically()
        {
            const int SaveTick = 150;
            const int ContinueTicks = 400;
            Map map = MapLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), TestMaps.Data);
            var original = new Simulation(7, map);
            List<Entity> group = SpawnCrowd(original.World, 0, map.StartPositions[0], 30);
            List<Entity> scouts = SpawnCrowd(original.World, 1, map.StartPositions[1], 3);

            original.Step(new Command[]
            {
                new MoveCommand(0, 0, Ids(group), map.StartPositions[1].Center),
                new MoveCommand(1, 0, Ids(scouts), map.StartPositions[0].Center),
            });

            for (int tick = 1; tick < SaveTick; tick++)
            {
                original.Step(NoCommands);
            }

            Assert.NotEmpty(original.World.MoveGroups);
            Assert.Contains(original.World.Entities, e => e.MoveMode == MoveMode.Path);

            var loaded = new Simulation(RoundTrip(original.World, map));
            Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());

            for (int tick = 0; tick < ContinueTicks; tick++)
            {
                original.Step(NoCommands);
                loaded.Step(NoCommands);
                Assert.Equal(original.World.ComputeHash(), loaded.World.ComputeHash());
            }
        }

        /// <summary>
        /// Uložený hash cesty (úkol 3.3) nikdy nezastará: během přesunu, kde
        /// jednotky cesty mění (odstrčení → nové A*, záložní A* z flow fieldu),
        /// se každých 5 kroků svět uloží a načte. Načtený svět spočítá hashe cest
        /// znovu z uložených dat – kdyby původní svět měl někde starý hash
        /// (cesta vyměněná bez přepočtu), hashe by se lišily.
        ///
        /// Proč je to důležité: zastaralý hash cesty by znamenal, že dva klienti
        /// se stejným stavem mají různý hash (falešný desync), nebo hůř – různý
        /// stav se stejným hashem (skutečný desync, který kontrola nepozná).
        /// </summary>
        [Fact]
        public void CachedPathHash_AlwaysMatchesPath()
        {
            const int CheckEvery = 5;
            const int MaxTicks = 1500;
            var simulation = new Simulation(3, TestMaps.OpenLand);
            World world = simulation.World;

            // Jednotky postavené do JEDNOHO bodu odpuzování rozstrčí do stran:
            // 12 jednotek skupiny se dostane mimo flow field (záložní A*)
            // a 5 jednotek s vlastním A* (pod hranicí flow fieldu) z cesty
            // (nový A* po odstrčení). Obojí vyrobí novou cestu.
            var group = new EntityId[12];
            var loners = new EntityId[5];
            FixVec2 groupSpot = new TileCoord(60, 50).Center;
            FixVec2 lonerSpot = new TileCoord(60, 80).Center;
            for (int i = 0; i < group.Length; i++)
            {
                group[i] = world.CreateEntity(0, groupSpot, Fix.FromFraction(1, 16), TestUnits.Ground, Fix.FromFraction(2, 5)).Id;
            }

            for (int i = 0; i < loners.Length; i++)
            {
                loners[i] = world.CreateEntity(0, lonerSpot, Fix.FromFraction(1, 16), TestUnits.Ground, Fix.FromFraction(2, 5)).Id;
            }

            simulation.Step(new Command[]
            {
                new MoveCommand(0, 0, group, new TileCoord(30, 50).Center),
                new MoveCommand(0, 0, loners, new TileCoord(30, 80).Center),
            });

            int pathChanges = 0;
            var lastPaths = new Dictionary<EntityId, IReadOnlyList<TileCoord>>();
            for (int tick = 1; tick < MaxTicks && AnyMoving(world); tick++)
            {
                simulation.Step(NoCommands);
                foreach (Entity unit in simulation.World.Entities)
                {
                    // Nová cesta = nové pole (cesta se nikdy nemění na místě).
                    if (lastPaths.TryGetValue(unit.Id, out IReadOnlyList<TileCoord>? last) && !ReferenceEquals(last, unit.Path) && unit.Path.Count > 0)
                    {
                        pathChanges++;
                    }

                    lastPaths[unit.Id] = unit.Path;
                }

                if (tick % CheckEvery == 0)
                {
                    World copy = RoundTrip(world, TestMaps.OpenLand);
                    Assert.True(copy.ComputeHash() == world.ComputeHash(), $"Krok {tick}: uložený hash cesty neodpovídá cestě.");
                }
            }

            Assert.True(pathChanges > 0, "Žádná jednotka nezměnila cestu – test nic neověřuje.");
        }

        /// <summary>
        /// Rozestaví <paramref name="count"/> bojovníků na středy průchozích dlaždic
        /// po čtvercových prstencích kolem <paramref name="center"/>.
        /// </summary>
        private static List<Entity> SpawnCrowd(World world, int owner, TileCoord center, int count)
        {
            var units = new List<Entity>(count);
            int ground = TestUnits.Ground;
            for (int r = 0; units.Count < count; r++)
            {
                for (int dy = -r; dy <= r && units.Count < count; dy++)
                {
                    for (int dx = -r; dx <= r && units.Count < count; dx++)
                    {
                        bool onRing = Math.Abs(dx) == r || Math.Abs(dy) == r;
                        int x = center.X + dx;
                        int y = center.Y + dy;
                        if (onRing && world.Map.IsInside(x, y) && world.Map.IsPassable(ground, x, y))
                        {
                            units.Add(world.CreateUnit(owner, Warrior, new TileCoord(x, y).Center));
                        }
                    }
                }
            }

            return units;
        }

        /// <summary>
        /// Odehraje přesun davu 200 jednotek: jeden MoveCommand, pak kroky
        /// do příchodu všech. V každém kroku ověří, že nikdo nestojí ve skále.
        /// </summary>
        /// <returns>Hash po každém kroku.</returns>
        private static List<ulong> RunCrowd(Map map, TileCoord spawn, FixVec2 target, int maxTicks, out World world, out int ticks)
        {
            var simulation = new Simulation(42, map);
            List<Entity> crowd = SpawnCrowd(simulation.World, 0, spawn, CrowdSize);
            var hashes = new List<ulong>();

            simulation.Step(new[] { new MoveCommand(0, 0, Ids(crowd), target) });
            hashes.Add(simulation.World.ComputeHash());

            ticks = RunUntilIdle(simulation, maxTicks, hashes);
            world = simulation.World;
            return hashes;
        }

        /// <summary>
        /// Krokuje, dokud se všechny jednotky nezastaví (nejvýš <paramref name="maxTicks"/>).
        /// Po každém kroku kontroluje, že nikdo nestojí na neprůchozí dlaždici.
        /// </summary>
        /// <returns>Počet provedených kroků.</returns>
        private static int RunUntilIdle(Simulation simulation, int maxTicks, List<ulong>? hashes = null)
        {
            int ticks = 0;
            while (ticks < maxTicks && AnyMoving(simulation.World))
            {
                simulation.Step(NoCommands);
                AssertNobodyOnImpassableTile(simulation.World);
                hashes?.Add(simulation.World.ComputeHash());
                ticks++;
            }

            Assert.False(AnyMoving(simulation.World), $"Některé jednotky se nezastavily ani za {maxTicks} kroků.");
            return ticks;
        }

        private static bool AnyMoving(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.HasMoveTarget)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Žádná ne-letecká jednotka nesmí stát na dlaždici, kam její způsob pohybu nesmí.</summary>
        private static void AssertNobodyOnImpassableTile(World world)
        {
            foreach (Entity entity in world.Entities)
            {
                if (!world.Map.Movement.MovementTypes[entity.MovementIndex].UsesPathfinding)
                {
                    continue;
                }

                TileCoord tile = TileCoord.FromPosition(entity.Position);
                Assert.True(
                    world.Map.IsPassable(entity.MovementIndex, tile.X, tile.Y),
                    $"Krok {world.CurrentTick}: jednotka {entity.Id} uvízla v překážce na {entity.Position}.");
            }
        }

        private static void AssertAllNear(World world, FixVec2 target, int radiusTiles)
        {
            Fix radius = Fix.FromInt(radiusTiles);
            Fix farthest = Fix.Zero;
            EntityId farthestId = EntityId.None;
            foreach (Entity unit in world.Entities)
            {
                Fix distance = FixVec2.Distance(unit.Position, target);
                if (distance > farthest)
                {
                    farthest = distance;
                    farthestId = unit.Id;
                }
            }

            Assert.True(farthest <= radius, $"Jednotka {farthestId} skončila {farthest} dlaždice od cíle {target} (povoleno {radiusTiles}).");
        }

        private static EntityId[] Ids(List<Entity> units)
        {
            var ids = new EntityId[units.Count];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            return ids;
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
