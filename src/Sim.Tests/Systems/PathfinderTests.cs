using System;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy hledání cesty pro jednotlivce (A*) přes <see cref="Pathfinder"/>
    /// na malých ručně navržených mapách 128 × 128.
    /// </summary>
    /// <remarks>
    /// Každá cesta se kontroluje nezávisle přes <see cref="PathAssert.IsValidGridPath"/>
    /// (sousední kroky, průchodnost, rohy, cena) – test tak nevěří tomu,
    /// co o sobě A* tvrdí.
    /// </remarks>
    public class PathfinderTests
    {
        private const int Size = 128;

        private static readonly int Ground = TestMaps.Movement("ground");
        private static readonly int Naval = TestMaps.Movement("naval");
        private static readonly int Hybrid = TestMaps.Movement("hybrid");
        private static readonly int Air = TestMaps.Movement("air");

        /// <summary>
        /// CESTA KOLEM PŘEKÁŽKY: svislá skalní zeď přes celou mapu s jedinou
        /// mezerou dole. Přímá čára vede zdí; cesta musí jít mezerou a nesmí
        /// vstoupit na skálu. Ověřuje základní funkci A* a pravidlo průchodnosti.
        /// </summary>
        [Fact]
        public void Path_GoesAroundWall_ThroughGap()
        {
            Map map = Build((x, y) => x == 64 && (y < 100 || y > 102) ? '#' : '.');
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(40, 20);
            var goal = new TileCoord(90, 20);

            PathResult path = pathfinder.FindPath(Ground, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Ground, start, path);
            Assert.True(path.ReachesRequestedGoal);
            bool usesGap = false;
            foreach (TileCoord tile in path.Waypoints)
            {
                usesGap |= tile.X == 64 && tile.Y >= 100 && tile.Y <= 102;
            }

            Assert.True(usesGap, "Cesta nevede mezerou ve zdi.");
            Assert.True(path.Cost > pathfinder.Costs.Heuristic(Ground, 50, 0), "Objížďka musí být dražší než přímá čára.");
        }

        /// <summary>
        /// Na otevřené souši je nejlevnější cesta přesně „oktilová vzdálenost“
        /// (šikmé kroky + zbytek rovně). Cena A* se tedy musí rovnat heuristice –
        /// ověřuje optimalitu A* i to, že heuristika nepřeceňuje.
        /// </summary>
        [Fact]
        public void OpenLand_PathCost_EqualsOctileDistance()
        {
            Map map = Build((x, y) => '.');
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(5, 7);
            var goal = new TileCoord(100, 40);

            PathResult path = pathfinder.FindPath(Ground, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Ground, start, path);
            Assert.Equal(pathfinder.Costs.Heuristic(Ground, 95, 33), path.Cost);
            Assert.Equal(95 + 1, path.Waypoints.Count); // max(|dx|, |dy|) kroků + start
        }

        /// <summary>
        /// Šikmý krok mezi dvěma skalami, které se dotýkají rohem, je zakázaný.
        /// Jinak by se jednotka „protáhla“ zdí z kamenů postavených šikmo.
        /// </summary>
        [Fact]
        public void Path_DoesNotCutCornersBetweenRocks()
        {
            Map map = Build((x, y) => (x == 50 && y == 50) || (x == 51 && y == 51) ? '#' : '.');
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(50, 51);
            var goal = new TileCoord(51, 50);

            PathResult path = pathfinder.FindPath(Ground, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Ground, start, path);
            Assert.True(path.Waypoints.Count > 2, "Cesta vedla šikmo přes roh skal.");
        }

        /// <summary>
        /// NEDOSAŽITELNÝ CÍL: cíl je uprostřed ostrova, pozemní jednotka stojí
        /// na pevnině. Jednotka jde na NEJBLIŽŠÍ dosažitelné místo k cíli
        /// (pobřeží pevniny naproti ostrovu) – ověřeno hrubou silou přes celou mapu.
        /// Zároveň A* nesmí prohledat celou pevninu: díky oblastem dosažitelnosti
        /// hledá rovnou k náhradnímu cíli.
        /// </summary>
        [Fact]
        public void UnreachableGoal_OnIsland_GoesToNearestReachableTile()
        {
            Map map = Build((x, y) => (x - 30) * (x - 30) + (y - 64) * (y - 64) <= 8 * 8 || x >= 70 ? '.' : 'W');
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(120, 10);
            var goal = new TileCoord(30, 64);

            PathResult path = pathfinder.FindPath(Ground, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Ground, start, path);
            Assert.False(path.ReachesRequestedGoal);
            Assert.Equal(goal, path.RequestedGoal);
            Assert.Equal(new TileCoord(70, 64), path.Goal);
            PathAssert.IsNearestReachable(map, Ground, start, goal, path.Goal);

            // Oblast pevniny má 58 · 128 = 7 424 dlaždic; cílené hledání jich rozvine zlomek.
            Assert.True(pathfinder.LastExpandedCount < 2000, "A* rozvinul " + pathfinder.LastExpandedCount + " dlaždic.");
        }

        /// <summary>
        /// Cíl uprostřed skály (neprůchozí dlaždice): jednotka jde na nejbližší
        /// průchozí dlaždici vedle skály. Typický případ: hráč klikne na útes.
        /// </summary>
        [Fact]
        public void GoalOnRock_GoesToNearestPassableTile()
        {
            Map map = Build((x, y) => x >= 60 && x <= 66 && y >= 60 && y <= 66 ? '#' : '.');
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(10, 63);
            var goal = new TileCoord(64, 63);

            PathResult path = pathfinder.FindPath(Ground, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Ground, start, path);
            Assert.Equal(new TileCoord(67, 63), path.Goal);
            PathAssert.IsNearestReachable(map, Ground, start, goal, path.Goal);
        }

        /// <summary>
        /// BROD vs. OBJÍŽĎKA: hluboká řeka (x 50–79) s brodem z mělké vody
        /// (řádky 50–53) a mostem ze souše (4 řádky od <paramref name="bridgeRow"/>).
        /// Mělká voda je pro pozemní jednotku 2× dražší. Brod se smí zvolit JEN
        /// tehdy, když je opravdu rychlejší než cesta přes most.
        /// </summary>
        /// <remarks>
        /// Ověřuje se dvojím způsobem: (1) očekávaná volba podle geometrie
        /// (most blízko → most; most daleko → brod) a (2) obecně: cena na mapě
        /// s brodem i mostem = levnější z map „jen brod“ a „jen most“,
        /// a brod se použije právě tehdy, když „jen brod“ je levnější.
        /// </remarks>
        [Theory]
        [InlineData(64, false)]  // most 13 řádků od přímé čáry: objížďka ≈ 81 dlaždic, brod ≈ 101
        [InlineData(110, true)]  // most daleko: objížďka ≈ 190 dlaždic, brod vyhraje
        public void Ford_IsChosenOnlyWhenFasterThanDetour(int bridgeRow, bool expectFord)
        {
            Func<int, int, char> River(bool ford, bool bridge) => (x, y) =>
            {
                if (x < 50 || x > 79)
                {
                    return '.';
                }

                if (ford && y >= 50 && y <= 53)
                {
                    return '~';
                }

                return bridge && y >= bridgeRow && y <= bridgeRow + 3 ? '.' : 'W';
            };

            var start = new TileCoord(30, 51);
            var goal = new TileCoord(100, 51);

            (Map both, PathResult viaBest) = Solve(River(ford: true, bridge: true), start, goal);
            (_, PathResult fordOnly) = Solve(River(ford: true, bridge: false), start, goal);
            (_, PathResult bridgeOnly) = Solve(River(ford: false, bridge: true), start, goal);

            bool usesFord = false;
            foreach (TileCoord tile in viaBest.Waypoints)
            {
                usesFord |= both.GetTerrainType(tile.X, tile.Y).Id == "shallow_water";
            }

            Assert.Equal(expectFord, usesFord);
            Assert.Equal(Math.Min(fordOnly.Cost, bridgeOnly.Cost), viaBest.Cost);
            Assert.Equal(fordOnly.Cost < bridgeOnly.Cost, usesFord);
        }

        /// <summary>
        /// Cena mělké vody: rovná chodba 100 dlaždic. Po mělké vodě stojí cesta
        /// přesně dvakrát víc než po souši (násobitel 50 % v movement.json);
        /// hybrid jde po mělké vodě plnou rychlostí, takže stejně jako po souši.
        /// </summary>
        [Fact]
        public void ShallowWater_CostsDoubleForGround_ButNotForHybrid()
        {
            var start = new TileCoord(10, 64);
            var goal = new TileCoord(110, 64);
            Map land = Build((x, y) => y == 64 ? '.' : '#');
            Map water = Build((x, y) => y == 64 ? '~' : '#');

            long landCost = new Pathfinder(land).FindPath(Ground, start, goal).Cost;
            long waterCost = new Pathfinder(water).FindPath(Ground, start, goal).Cost;
            long hybridWaterCost = new Pathfinder(water).FindPath(Hybrid, start, goal).Cost;

            Assert.Equal(2 * landCost, waterCost);
            Assert.Equal(landCost, hybridWaterCost);
        }

        /// <summary>
        /// LOĎ NEVYJEDE NA SOUŠ: kanál ve tvaru „U“ (hluboká i mělká voda) kolem
        /// pevniny. Přímá čára z levého do pravého ramene vede přes souš; loď
        /// musí objet celé U. Hybrid na stejné mapě smí jít přes souš, takže
        /// jeho cesta je výrazně levnější – rozdíl ukazuje, že každý způsob
        /// pohybu hledá ve SVÉM grafu.
        /// </summary>
        [Fact]
        public void Ship_StaysOnWater_AroundTheLand()
        {
            Map map = Build(UChannel);
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(15, 15);
            var goal = new TileCoord(112, 15);

            PathResult ship = pathfinder.FindPath(Naval, start, goal);
            PathResult hybrid = pathfinder.FindPath(Hybrid, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Naval, start, ship);
            Assert.True(ship.ReachesRequestedGoal);
            foreach (TileCoord tile in ship.Waypoints)
            {
                Assert.NotEqual("land", map.GetTerrainType(tile.X, tile.Y).Id);
            }

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Hybrid, start, hybrid);
            Assert.True(hybrid.Cost * 2 < ship.Cost, "Hybrid by měl jít přes souš zkratkou.");
        }

        /// <summary>
        /// Loď poslaná na souš (doprostřed pevniny) dopluje k nejbližšímu
        /// místu na vodě a nevyjede na břeh.
        /// </summary>
        [Fact]
        public void Ship_SentOnLand_StopsAtNearestWater()
        {
            Map map = Build(UChannel);
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(15, 15);
            var goal = new TileCoord(64, 64);

            PathResult ship = pathfinder.FindPath(Naval, start, goal);

            PathAssert.IsValidGridPath(map, pathfinder.Costs, Naval, start, ship);
            Assert.False(ship.ReachesRequestedGoal);
            PathAssert.IsNearestReachable(map, Naval, start, goal, ship.Goal);
            foreach (TileCoord tile in ship.Waypoints)
            {
                Assert.NotEqual("land", map.GetTerrainType(tile.X, tile.Y).Id);
            }
        }

        /// <summary>
        /// Letec nehledá cestu: letí přímo ze startu do cíle i přes skály
        /// a hlubokou vodu (CLAUDE.md, sekce 4). Flow field pro letce nedává
        /// smysl – dotaz je chyba v kódu.
        /// </summary>
        [Fact]
        public void Air_FliesDirectly_OverAnyTerrain()
        {
            Map map = Build((x, y) => x > 30 && x < 90 ? (y % 2 == 0 ? '#' : 'W') : '.');
            var pathfinder = new Pathfinder(map);
            var start = new TileCoord(10, 10);
            var goal = new TileCoord(120, 100);

            PathResult path = pathfinder.FindPath(Air, start, goal);

            Assert.True(path.IsDirect);
            Assert.True(path.ReachesRequestedGoal);
            Assert.Equal(new[] { start, goal }, path.Waypoints);
            Assert.Throws<InvalidOperationException>(() => pathfinder.BuildFlowField(Air, goal, start));
        }

        /// <summary>
        /// Jednotka stojící na neprůchozí dlaždici (pozemní jednotka v hluboké
        /// vodě) cestu nemá – výsledek „nenalezeno“, ne výjimka ani nesmyslná cesta.
        /// Start/cíl mimo mapu je naopak chyba volajícího (výjimka).
        /// </summary>
        [Fact]
        public void StartOnImpassableTile_ReturnsNotFound_AndOutsideMapThrows()
        {
            Map map = Build((x, y) => x < 10 ? 'W' : '.');
            var pathfinder = new Pathfinder(map);

            PathResult path = pathfinder.FindPath(Ground, new TileCoord(5, 5), new TileCoord(50, 50));

            Assert.False(path.Found);
            Assert.Empty(path.Waypoints);
            Assert.Throws<ArgumentOutOfRangeException>(() => pathfinder.FindPath(Ground, new TileCoord(5, 5), new TileCoord(Size, 0)));
        }

        /// <summary>Start = cíl: cesta z jediné dlaždice s nulovou cenou.</summary>
        [Fact]
        public void StartEqualsGoal_IsSingleTilePath()
        {
            Map map = Build((x, y) => '.');
            var tile = new TileCoord(20, 20);

            PathResult path = new Pathfinder(map).FindPath(Ground, tile, tile);

            Assert.Equal(new[] { tile }, path.Waypoints);
            Assert.Equal(0, path.Cost);
        }

        /// <summary>
        /// DETERMINISMUS: 300 náhodných dotazů (ground, naval, hybrid) na testovací
        /// mapě 2 hráčů. Stejné dotazy dají bit po bitu stejné cesty:
        /// (1) u nového pathfinderu, (2) u téhož pathfinderu podruhé – jeho pomocná
        /// pole jsou už „špinavá“ z předchozích hledání (generační razítka
        /// nesmí nic ovlivnit), (3) u pathfinderu, který předtím řešil úplně
        /// jiné dotazy. Na otevřené ploše je hodně stejně drahých cest, takže
        /// test zachytí i nedeterministické rozhodování shod.
        /// </summary>
        [Fact]
        public void SameQueries_GiveIdenticalPaths()
        {
            Map map = MapLoader.Load(TestMaps.RepoMapPath(TestMaps.TwoPlayerMapFile), TestMaps.Data);
            var first = new Pathfinder(map);
            var warmedUp = new Pathfinder(map);
            RunQueries(map, warmedUp, seed: 999, count: 50);

            ulong a = RunQueries(map, first, seed: 42, count: 300);
            ulong b = RunQueries(map, first, seed: 42, count: 300);
            ulong c = RunQueries(map, warmedUp, seed: 42, count: 300);

            Assert.Equal(a, b);
            Assert.Equal(a, c);
        }

        /// <summary>
        /// Provede náhodné dotazy a vrátí hash všech výsledků (body trasy, cena, cíl).
        /// Ověří i platnost každé cesty.
        /// </summary>
        private static ulong RunQueries(Map map, Pathfinder pathfinder, ulong seed, int count)
        {
            SimRandom random = SimRandom.FromSeed(seed);
            int[] movements = { Ground, Naval, Hybrid };
            var hasher = new StateHasher();
            int found = 0;

            for (int i = 0; i < count; i++)
            {
                int movement = movements[i % movements.Length];
                var start = new TileCoord(random.NextInt(map.Width), random.NextInt(map.Height));
                var goal = new TileCoord(random.NextInt(map.Width), random.NextInt(map.Height));
                PathResult path = pathfinder.FindPath(movement, start, goal);

                hasher.Add(path.Found);
                hasher.Add(path.Cost);
                hasher.Add(path.Goal.X);
                hasher.Add(path.Goal.Y);
                hasher.Add(path.Waypoints.Count);
                foreach (TileCoord tile in path.Waypoints)
                {
                    hasher.Add(tile.X);
                    hasher.Add(tile.Y);
                }

                if (path.Found)
                {
                    found++;
                    PathAssert.IsValidGridPath(map, pathfinder.Costs, movement, start, path);
                }
            }

            Assert.True(found > count / 4, "Příliš málo nalezených cest (" + found + ") – test by nic neověřil.");
            return hasher.Value;
        }

        /// <summary>
        /// Kanál „U“: levé rameno x 10–19, pravé x 108–117 (y 10–117), dno
        /// y 108–117. Hluboká voda, ve dně pás mělké. Jinde souš.
        /// </summary>
        private static char UChannel(int x, int y)
        {
            bool inRange = x >= 10 && x <= 117 && y >= 10 && y <= 117;
            bool arm = x <= 19 || x >= 108 || y >= 108;
            if (!inRange || !arm)
            {
                return '.';
            }

            return y >= 112 && y <= 113 ? '~' : 'W';
        }

        private static (Map Map, PathResult Path) Solve(Func<int, int, char> terrain, TileCoord start, TileCoord goal)
        {
            Map map = Build(terrain);
            var pathfinder = new Pathfinder(map);
            PathResult path = pathfinder.FindPath(Ground, start, goal);
            PathAssert.IsValidGridPath(map, pathfinder.Costs, Ground, start, path);
            Assert.True(path.ReachesRequestedGoal);
            return (map, path);
        }

        private static Map Build(Func<int, int, char> terrain)
        {
            return TestMaps.Parse(new MapTextBuilder(Size, Size) { Terrain = terrain, Surface = null }.Build());
        }
    }
}
