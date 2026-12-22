using System;
using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Kontrola svahů výškové mřížky (úkol 6.5a): průchozí dlaždice strmější než limit
    /// = varování. Simulace svahy nezná, jednotka by do srázu vyběhla plnou rychlostí.
    /// </summary>
    public static class MapSlopeCheck
    {
        /// <summary>Nejvýš tolik varování s místem; zbytek se shrne jedním řádkem.</summary>
        public const int MaxReported = 10;

        /// <summary>
        /// Najde příliš strmé dlaždice. Sklon = největší rozdíl výšek podél hrany dlaždice
        /// (hrana měří 100 cm, takže rozdíl v cm je rovnou sklon v %).
        /// </summary>
        /// <remarks>
        /// Voda výškovou mřížku nepoužívá (dno určuje herní vrstva, hladina je jedna rovina):
        /// kopec nakreslený na vodní dlaždici by na břehu skončil srázem. U vody se proto
        /// s limitem porovnává sama výška rohu. VÝKON: závisí na velikosti mapy – jednou při načtení.
        /// </remarks>
        public static IReadOnlyList<MapWarning> Check(Map map, MapHeightLayer heights, int maxSlopePercent)
        {
            if (heights.Width != map.Width || heights.Height != map.Height)
            {
                throw new ArgumentException("Výšková mřížka nemá rozměry mapy.", nameof(heights));
            }

            var warnings = new List<MapWarning>();
            int steep = 0;
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    int a = heights.GetCorner(x, y);
                    int b = heights.GetCorner(x + 1, y);
                    int c = heights.GetCorner(x, y + 1);
                    int d = heights.GetCorner(x + 1, y + 1);
                    if ((a | b | c | d) == 0 || !IsWalkable(map, x, y, out bool water))
                    {
                        continue;
                    }

                    int slope = water
                        ? Math.Max(Math.Max(Math.Abs(a), Math.Abs(b)), Math.Max(Math.Abs(c), Math.Abs(d)))
                        : Math.Max(Math.Max(Math.Abs(a - b), Math.Abs(c - d)), Math.Max(Math.Abs(a - c), Math.Abs(b - d)));
                    if (slope <= maxSlopePercent)
                    {
                        continue;
                    }

                    if (++steep <= MaxReported)
                    {
                        warnings.Add(new MapWarning(new TileCoord(x, y), "Příliš strmý svah " + slope + " % na [" + x + ", " + y + "] (limit " + maxSlopePercent + " %)."));
                    }
                }
            }

            if (steep > MaxReported)
            {
                warnings.Add(new MapWarning(warnings[0].Tile, "Příliš strmých svahů je celkem " + steep + "."));
            }

            return warnings;
        }

        /// <summary>Projde dlaždicí něco, co chodí nebo plave? A je to voda (loď projde)?</summary>
        private static bool IsWalkable(Map map, int x, int y, out bool water)
        {
            int terrain = map.GetTerrain(x, y);
            bool walkable = false;
            for (int m = 0; m < map.Movement.MovementTypes.Count; m++)
            {
                walkable |= map.Movement.MovementTypes[m].UsesPathfinding && map.Movement.IsPassable(m, terrain);
            }

            string id = map.Movement.TerrainTypes[terrain].Id;
            water = id == ShallowWaterId || id == DeepWaterId;
            return walkable;
        }

        /// <summary>Id typů vody z <c>movement.json</c>.</summary>
        private const string ShallowWaterId = "shallow_water";
        private const string DeepWaterId = "deep_water";
    }
}
