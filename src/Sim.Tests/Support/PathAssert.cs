using System;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;
using Xunit;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Společné kontroly cest pro testy hledání cesty.
    /// </summary>
    /// <remarks>
    /// Kontrola je NEZÁVISLÁ na implementaci: cenu cesty přepočítá krok po kroku
    /// přímo z mapy a tabulky cen. Kdyby A* vrátil jinou cenu, než jakou cesta
    /// opravdu má, nebo cestu se „skokem“ či řezáním rohu, test to odhalí.
    /// </remarks>
    public static class PathAssert
    {
        /// <summary>
        /// Ověří, že cesta po mřížce je platná: začíná na startu, končí na
        /// <see cref="PathResult.Goal"/>, každý krok vede na sousední průchozí
        /// dlaždici, šikmé kroky neřežou rohy a <see cref="PathResult.Cost"/>
        /// odpovídá součtu cen kroků.
        /// </summary>
        public static void IsValidGridPath(Map map, PathCostTable costs, int movement, TileCoord start, PathResult path)
        {
            Assert.True(path.Found, "Cesta nenalezena.");
            Assert.False(path.IsDirect);
            Assert.Equal(start, path.Waypoints[0]);
            Assert.Equal(path.Goal, path.Waypoints[path.Waypoints.Count - 1]);

            long cost = 0;
            for (int i = 0; i < path.Waypoints.Count; i++)
            {
                TileCoord tile = path.Waypoints[i];
                Assert.True(map.IsPassable(movement, tile.X, tile.Y), "Neprůchozí dlaždice " + tile + " na cestě.");
                if (i == 0)
                {
                    continue;
                }

                TileCoord previous = path.Waypoints[i - 1];
                int dx = tile.X - previous.X;
                int dy = tile.Y - previous.Y;
                Assert.True(Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1 && (dx != 0 || dy != 0), "Skok " + previous + " → " + tile + ".");

                bool diagonal = dx != 0 && dy != 0;
                if (diagonal)
                {
                    Assert.True(
                        map.IsPassable(movement, previous.X + dx, previous.Y) && map.IsPassable(movement, previous.X, previous.Y + dy),
                        "Řezání rohu " + previous + " → " + tile + ".");
                }

                cost += PathCostTable.EdgeCost(TileCost(map, costs, movement, previous), TileCost(map, costs, movement, tile), diagonal);
            }

            Assert.Equal(cost, path.Cost);
        }

        /// <summary>Cena dlaždice pro způsob pohybu.</summary>
        public static int TileCost(Map map, PathCostTable costs, int movement, TileCoord tile)
        {
            return costs.GetTileCost(movement, map.GetTerrain(tile.X, tile.Y));
        }

        /// <summary>
        /// Hrubou silou (přes všechny dlaždice) ověří, že <paramref name="chosen"/>
        /// je nejbližší dlaždice k <paramref name="goal"/> v oblasti startu.
        /// </summary>
        public static void IsNearestReachable(Map map, int movement, TileCoord start, TileCoord goal, TileCoord chosen)
        {
            int region = map.Regions.GetRegion(movement, start);
            Assert.Equal(region, map.Regions.GetRegion(movement, chosen));

            long chosenDistance = DistanceSquared(goal, chosen);
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    if (map.Regions.GetRegion(movement, x, y) == region)
                    {
                        Assert.True(
                            DistanceSquared(goal, new TileCoord(x, y)) >= chosenDistance,
                            "Dlaždice [" + x + ", " + y + "] je k cíli blíž než zvolená " + chosen + ".");
                    }
                }
            }
        }

        /// <summary>Druhá mocnina vzdálenosti dvou dlaždic.</summary>
        public static long DistanceSquared(TileCoord a, TileCoord b)
        {
            long dx = a.X - b.X;
            long dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }
    }
}
