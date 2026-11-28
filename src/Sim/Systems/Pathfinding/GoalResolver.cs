using System;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Náhrada nedosažitelného cíle: najde dlaždici v dané oblasti
    /// dosažitelnosti, která je požadovanému cíli NEJBLÍŽ (vzdušnou čarou).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Proč ne „pusť A* a uvidíme“: A* k nedosažitelnému cíli by prošel celou
    /// oblast jednotky (klidně milion dlaždic), než by zjistil, že cesta není.
    /// Díky oblastem z úkolu 2.2 to víme předem v O(1) a hledáme jen v okolí cíle.
    /// </para>
    /// <para>
    /// Algoritmus: prohledávání po prstencích (Chebyševových „čtvercích“)
    /// kolem cíle: poloměr 1, 2, 3… Každá dlaždice prstence r je od cíle
    /// vzdálená aspoň r, takže jakmile r² překročí nejlepší nalezenou druhou
    /// mocninu vzdálenosti, lepší kandidát už nemůže existovat a končíme.
    /// (Nestačí skončit u prvního nalezeného prstence – dlaždice v rohu
    /// prstence r je dál než dlaždice na hraně prstence r+1.)
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy jen nepřímo – cena je úměrná ploše
    /// kolem cíle (≈ (2r)² dlaždic, r = vzdálenost k nejbližšímu dosažitelnému
    /// místu), typicky pár desítek dlaždic (cíl kousek za pobřežím).
    /// </para>
    /// </remarks>
    internal static class GoalResolver
    {
        /// <summary>
        /// Najde nejbližší dlaždici k <paramref name="goal"/>, která patří do oblasti
        /// <paramref name="region"/> pro daný způsob pohybu.
        /// </summary>
        /// <returns>True a nalezenou dlaždici; false, když oblast nemá žádnou dlaždici (nemělo by nastat).</returns>
        public static bool TryResolve(Map map, int movementIndex, int region, TileCoord goal, out TileCoord resolved)
        {
            ReachabilityRegions regions = map.Regions;
            if (regions.GetRegion(movementIndex, goal) == region)
            {
                resolved = goal;
                return true;
            }

            long bestDistanceSquared = long.MaxValue;
            int bestIndex = -1;
            int maxRadius = Math.Max(map.Width, map.Height);

            for (int r = 1; r <= maxRadius; r++)
            {
                if ((long)r * r > bestDistanceSquared)
                {
                    break;
                }

                // DETERMINISMUS: prstenec se prochází v pevném pořadí (řádky shora,
                // v řádku zleva) a shoda vzdálenosti se rozhoduje menším indexem
                // dlaždice – výsledek nezávisí na pořadí procházení.
                for (int dy = -r; dy <= r; dy++)
                {
                    bool edgeRow = dy == -r || dy == r;
                    int step = edgeRow ? 1 : 2 * r;
                    for (int dx = -r; dx <= r; dx += step)
                    {
                        int x = goal.X + dx;
                        int y = goal.Y + dy;
                        if (!map.IsInside(x, y) || regions.GetRegion(movementIndex, x, y) != region)
                        {
                            continue;
                        }

                        long distanceSquared = (long)dx * dx + (long)dy * dy;
                        int index = y * map.Width + x;
                        if (distanceSquared < bestDistanceSquared
                            || (distanceSquared == bestDistanceSquared && index < bestIndex))
                        {
                            bestDistanceSquared = distanceSquared;
                            bestIndex = index;
                        }
                    }
                }
            }

            if (bestIndex < 0)
            {
                resolved = goal;
                return false;
            }

            resolved = new TileCoord(bestIndex % map.Width, bestIndex / map.Width);
            return true;
        }
    }
}
