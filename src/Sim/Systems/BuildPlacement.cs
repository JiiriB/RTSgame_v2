using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Kontrola místa stavby (úkol 4.3) ve dvou chvílích:
    /// krok 1 – při zadání příkazu (<see cref="CheckOrder"/>), podle ZNALOSTI
    /// týmu; krok 3 – když stavitel dorazí k ploše (<see cref="CheckStart"/>),
    /// podle SKUTEČNOSTI.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč dvě různé kontroly.</b> Při zadání příkazu hráč vidí jen to, co
    /// zná jeho tým. Kdyby se příkaz odmítal podle skutečnosti, hráč by
    /// odmítnutím zjistil, že v mlze vyrostla nepřátelská budova – únik
    /// informace. Při zahájení stavby už stavitel stojí u plochy a vidí ji,
    /// takže skutečnost = znalost a kontrola musí být přesná (nepřítel na
    /// ploše, nová překážka, utracené suroviny).
    /// </para>
    /// <para>
    /// Pořadí kontrol je pevné (mapa → terén → objekty → nepřítel → suroviny):
    /// hráč dostane vždy ten „nejzákladnější“ důvod a výsledek je všude stejný.
    /// </para>
    /// </remarks>
    public static class BuildPlacement
    {
        /// <summary>
        /// Krok 1: vejde se budova, stojí na povoleném terénu, nepřekrývá
        /// ložisko ani budovu, jak je zná tým hráče, a má hráč dost surovin?
        /// </summary>
        public static BuildProblem CheckOrder(World world, int playerId, BuildingDef type, TileCoord origin)
        {
            BuildProblem problem = CheckMapAndTerrain(world.Map, type, origin);
            if (problem != BuildProblem.None)
            {
                return problem;
            }

            // Objekty podle znalosti týmu; vlastní a spojenecké základy tým zná
            // vždy (nejsou ve vrstvě překážek, proto zvlášť).
            int team = world.TeamOf(playerId);
            int[] known = world.KnownObstacles(team);
            for (int y = origin.Y; y < origin.Y + type.Height; y++)
            {
                for (int x = origin.X; x < origin.X + type.Width; x++)
                {
                    if (known[(y * world.Map.Width) + x] != ObstacleLayer.Empty)
                    {
                        return BuildProblem.Occupied;
                    }
                }
            }

            foreach (Building building in world.Buildings)
            {
                if (!building.IsPlaced && world.TeamOf(building.OwnerId) == team && building.Overlaps(origin, type.Width, type.Height))
                {
                    return BuildProblem.Occupied;
                }
            }

            return world.GetResources(playerId).CanAfford(type.Cost) ? BuildProblem.None : BuildProblem.NotEnoughResources;
        }

        /// <summary>
        /// Krok 3: stavitel dorazil k ploše – znovu místo (podle skutečnosti),
        /// nepřítel na ploše a suroviny. Vlastní a spojenecké jednotky na ploše
        /// stavbu neblokují (uhnou z ní).
        /// </summary>
        public static BuildProblem CheckStart(World world, int playerId, BuildingDef type, TileCoord origin)
        {
            BuildProblem problem = CheckMapAndTerrain(world.Map, type, origin);
            if (problem != BuildProblem.None)
            {
                return problem;
            }

            if (!world.IsAreaFree(origin, type.Width, type.Height))
            {
                return BuildProblem.Occupied;
            }

            foreach (Entity unit in world.Entities)
            {
                if (!world.AreAllies(unit.OwnerId, playerId) && IsOnPlot(world, unit, origin, type.Width, type.Height))
                {
                    return BuildProblem.EnemyOnSite;
                }
            }

            return world.GetResources(playerId).CanAfford(type.Cost) ? BuildProblem.None : BuildProblem.NotEnoughResources;
        }

        /// <summary>
        /// Stojí jednotka „na ploše“? Pozemní, vodní a hybridní jednotka, jejíž
        /// kruh (kolizní poloměr) zasahuje do obdélníku plochy. Letci plochu
        /// neblokují – budovy jim nevadí (CLAUDE.md, „Terén a způsoby pohybu“).
        /// </summary>
        /// <remarks>
        /// Princip: nejbližší bod obdélníku k středu jednotky (ořezání souřadnic
        /// do mezí obdélníku) a porovnání čtverce vzdálenosti s čtvercem poloměru –
        /// celočíselně, bez odmocniny. Dotyk (vzdálenost = poloměr) se nepočítá.
        /// </remarks>
        public static bool IsOnPlot(World world, Entity unit, TileCoord origin, int width, int height)
        {
            if (!world.Map.Movement.MovementTypes[unit.MovementIndex].UsesPathfinding)
            {
                return false;
            }

            long minX = Fix.FromInt(origin.X).Raw;
            long minY = Fix.FromInt(origin.Y).Raw;
            long maxX = Fix.FromInt(origin.X + width).Raw;
            long maxY = Fix.FromInt(origin.Y + height).Raw;
            long px = unit.Position.X.Raw;
            long py = unit.Position.Y.Raw;
            long dx = px < minX ? minX - px : (px > maxX ? px - maxX : 0);
            long dy = py < minY ? minY - py : (py > maxY ? py - maxY : 0);
            long radius = unit.CollisionRadius.Raw;
            bool inside = px > minX && px < maxX && py > minY && py < maxY;
            return inside || (dx * dx) + (dy * dy) < radius * radius;
        }

        /// <summary>Budova se vejde na mapu a každá její dlaždice má povolený terén.</summary>
        private static BuildProblem CheckMapAndTerrain(Map map, BuildingDef type, TileCoord origin)
        {
            if (!map.IsInside(origin) || !map.IsInside(origin.X + type.Width - 1, origin.Y + type.Height - 1))
            {
                return BuildProblem.OutsideMap;
            }

            for (int y = origin.Y; y < origin.Y + type.Height; y++)
            {
                for (int x = origin.X; x < origin.X + type.Width; x++)
                {
                    if (!type.AllowsTerrain(map.GetTerrainType(x, y).Id))
                    {
                        return BuildProblem.ForbiddenTerrain;
                    }
                }
            }

            return BuildProblem.None;
        }
    }
}
