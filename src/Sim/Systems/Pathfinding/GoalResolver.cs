using System;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Náhrada nedosažitelného cíle: najde dlaždici v dané oblasti
    /// dosažitelnosti, která je požadovanému cíli NEJBLÍŽ (vzdušnou čarou)
    /// a není na ní překážka, o které tým ví.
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
    /// Oblasti dosažitelnosti jsou jen pro STATICKÝ terén (CLAUDE.md). Známé
    /// překážky (ložiska, budovy) se tu jen přeskakují – „klik na strom“ tak
    /// skončí na nejbližší volné dlaždici vedle něj. Zda je volná dlaždice
    /// opravdu dosažitelná (není obklíčená budovami), řeší až A* svým
    /// nejbližším dosažitelným místem (<see cref="AStarSearch"/>).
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
        /// <param name="map">Mapa.</param>
        /// <param name="blocked">Známé překážky týmu (ID objektu na dlaždici), nebo null.</param>
        /// <param name="movementIndex">Způsob pohybu.</param>
        /// <param name="region">Oblast dosažitelnosti jednotky.</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <param name="resolved">Nalezená dlaždice.</param>
        /// <returns>True a nalezenou dlaždici; false, když oblast nemá žádnou volnou dlaždici.</returns>
        public static bool TryResolve(Map map, int[]? blocked, int movementIndex, int region, TileCoord goal, out TileCoord resolved)
        {
            ReachabilityRegions regions = map.Regions;
            if (regions.GetRegion(movementIndex, goal) == region && !IsBlocked(map, blocked, goal.X, goal.Y))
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
                        if (!map.IsInside(x, y) || regions.GetRegion(movementIndex, x, y) != region || IsBlocked(map, blocked, x, y))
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

        /// <summary>Stojí na dlaždici (uvnitř mapy) známá překážka?</summary>
        private static bool IsBlocked(Map map, int[]? blocked, int x, int y)
        {
            return blocked != null && blocked[(y * map.Width) + x] != ObstacleLayer.Empty;
        }
    }
}
