using System;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Systems
{
    /// <summary>
    /// Testy flow fieldu (<see cref="FlowField"/>) pro skupinu se společným cílem.
    /// </summary>
    /// <remarks>
    /// Klíčová vlastnost: flow field a A* pracují se stejným grafem, takže
    /// cena z libovolné dlaždice do cíle musí vyjít v obou STEJNĚ. Kdyby se
    /// lišila, skupina (flow field) a jednotlivec (A*) by se na stejném místě
    /// rozhodly jinak – třeba jeden brodem a druhý přes most.
    /// </remarks>
    public class FlowFieldTests
    {
        private const int Size = 128;

        private static readonly int Ground = TestMaps.Movement("ground");
        private static readonly int Naval = TestMaps.Movement("naval");

        /// <summary>
        /// Řeka s brodem i mostem a skalní zdí: cena flow fieldu na každé
        /// 9. dlaždici = cena optimální cesty A* z té dlaždice do cíle.
        /// </summary>
        [Fact]
        public void FieldCost_EqualsAStarCost()
        {
            Map map = Build(RiverWithFordAndWall);
            var pathfinder = new Pathfinder(map);
            var goal = new TileCoord(110, 40);
            FlowField field = pathfinder.BuildFlowField(Ground, goal, new TileCoord(5, 5))!;

            int compared = 0;
            for (int tile = 0; tile < Size * Size; tile += 9)
            {
                var start = new TileCoord(tile % Size, tile / Size);
                if (!field.HasRoute(start))
                {
                    continue;
                }

                Assert.Equal(pathfinder.FindPath(Ground, start, goal).Cost, field.GetCost(start));
                compared++;
            }

            Assert.True(compared > 1000);
        }

        /// <summary>
        /// Z KAŽDÉ dosažitelné dlaždice vede pole do cíle: každý krok je povolený
        /// (průchozí, bez řezání rohu), cena po každém kroku přesně klesne
        /// o cenu kroku a nikde nevznikne cyklus.
        /// </summary>
        [Fact]
        public void FollowingField_FromEveryTile_ReachesGoal()
        {
            Map map = Build(RiverWithFordAndWall);
            var pathfinder = new Pathfinder(map);
            var goal = new TileCoord(110, 40);
            FlowField field = pathfinder.BuildFlowField(Ground, goal, goal)!;
            Assert.Equal(GridDirections.None, field.GetDirection(goal));

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    var tile = new TileCoord(x, y);
                    if (!field.HasRoute(tile))
                    {
                        Assert.False(map.Regions.AreConnected(Ground, tile, goal), "Dosažitelná dlaždice " + tile + " nemá cestu.");
                        continue;
                    }

                    FollowToGoal(map, pathfinder.Costs, Ground, field, tile);
                }
            }
        }

        /// <summary>
        /// NEDOSAŽITELNÝ CÍL u skupiny: cíl na ostrově, skupina na pevnině.
        /// Pole vede na nejbližší dosažitelné místo v oblasti referenční jednotky;
        /// dlaždice na ostrově (jiná oblast) cestu nemají.
        /// </summary>
        [Fact]
        public void UnreachableGoal_FieldLeadsToNearestReachableTile()
        {
            Map map = Build((x, y) => (x - 30) * (x - 30) + (y - 64) * (y - 64) <= 8 * 8 || x >= 70 ? '.' : 'W');
            var pathfinder = new Pathfinder(map);
            var unit = new TileCoord(120, 10);
            var goal = new TileCoord(30, 64);

            FlowField field = pathfinder.BuildFlowField(Ground, goal, unit)!;

            Assert.Equal(goal, field.RequestedGoal);
            PathAssert.IsNearestReachable(map, Ground, unit, goal, field.Goal);
            Assert.True(field.HasRoute(unit));
            Assert.False(field.HasRoute(goal));
            Assert.False(field.HasRoute(new TileCoord(50, 64))); // moře
        }

        /// <summary>
        /// Pole pro loď nikdy neukáže na souš: na jezeře s ostrůvkem a zálivy
        /// vede každý směr z vodní dlaždice zase na vodu. Dlaždice souše cestu nemají.
        /// </summary>
        [Fact]
        public void ShipField_NeverPointsOnLand()
        {
            Map map = Build((x, y) =>
            {
                bool lake = x >= 20 && x <= 107 && y >= 20 && y <= 107;
                bool islet = x >= 55 && x <= 70 && y >= 40 && y <= 90;
                return lake && !islet ? (x < 40 ? '~' : 'W') : '.';
            });
            var pathfinder = new Pathfinder(map);
            var goal = new TileCoord(100, 64);
            FlowField field = pathfinder.BuildFlowField(Naval, goal, goal)!;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    var tile = new TileCoord(x, y);
                    bool land = map.GetTerrainType(x, y).Id == "land";
                    Assert.Equal(!land, field.HasRoute(tile));
                    if (field.TryGetNextTile(tile, out TileCoord next))
                    {
                        Assert.NotEqual("land", map.GetTerrainType(next.X, next.Y).Id);
                    }
                }
            }
        }

        /// <summary>
        /// DETERMINISMUS: dva výpočty stejného pole (i z různých instancí
        /// pathfinderu) dají na každé dlaždici stejný směr i cenu.
        /// </summary>
        [Fact]
        public void SameGoal_GivesIdenticalField()
        {
            Map map = Build(RiverWithFordAndWall);
            var goal = new TileCoord(110, 40);
            FlowField first = new Pathfinder(map).BuildFlowField(Ground, goal, goal)!;
            FlowField second = new Pathfinder(map).BuildFlowField(Ground, goal, goal)!;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    var tile = new TileCoord(x, y);
                    Assert.Equal(first.GetDirection(tile), second.GetDirection(tile));
                    Assert.Equal(first.GetCost(tile), second.GetCost(tile));
                }
            }
        }

        /// <summary>
        /// Jde po poli z <paramref name="tile"/> do cíle a ověří každý krok.
        /// Cena musí klesnout přesně o cenu kroku – pak je cyklus nemožný
        /// a počet kroků je omezený.
        /// </summary>
        private static void FollowToGoal(Map map, PathCostTable costs, int movement, FlowField field, TileCoord tile)
        {
            TileCoord current = tile;
            for (int steps = 0; steps <= Size * Size; steps++)
            {
                if (!field.TryGetNextTile(current, out TileCoord next))
                {
                    Assert.Equal(field.Goal, current);
                    return;
                }

                int dx = next.X - current.X;
                int dy = next.Y - current.Y;
                bool diagonal = dx != 0 && dy != 0;
                Assert.True(map.IsPassable(movement, next.X, next.Y));
                if (diagonal)
                {
                    Assert.True(map.IsPassable(movement, current.X + dx, current.Y) && map.IsPassable(movement, current.X, current.Y + dy));
                }

                long edge = PathCostTable.EdgeCost(
                    PathAssert.TileCost(map, costs, movement, current),
                    PathAssert.TileCost(map, costs, movement, next),
                    diagonal);
                Assert.Equal(field.GetCost(current) - edge, field.GetCost(next));
                current = next;
            }

            Assert.Fail("Pole z " + tile + " nevede do cíle.");
        }

        /// <summary>
        /// Hluboká řeka x 50–59 s brodem (řádky 30–33) a mostem (řádky 90–93),
        /// za řekou skalní zeď x = 85 s mezerou v řádcích 60–62. Ostrůvek
        /// souše uprostřed řeky (y 5–8) je samostatná oblast.
        /// </summary>
        private static char RiverWithFordAndWall(int x, int y)
        {
            if (x >= 50 && x <= 59)
            {
                if (y >= 30 && y <= 33)
                {
                    return '~';
                }

                if ((y >= 90 && y <= 93) || (x >= 53 && x <= 56 && y >= 5 && y <= 8))
                {
                    return '.';
                }

                return 'W';
            }

            return x == 85 && (y < 60 || y > 62) ? '#' : '.';
        }

        private static Map Build(Func<int, int, char> terrain)
        {
            return TestMaps.Parse(new MapTextBuilder(Size, Size) { Terrain = terrain, Surface = null }.Build());
        }
    }
}
