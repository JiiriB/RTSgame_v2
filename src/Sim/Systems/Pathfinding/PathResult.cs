using System;
using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Výsledek hledání cesty: seznam bodů trasy (dlaždic), cena a informace,
    /// zda jednotka dojde na požadovaný cíl, nebo jen na nejbližší dosažitelné místo.
    /// </summary>
    /// <remarks>
    /// Body trasy (<see cref="Waypoints"/>): jednotka jde mezi po sobě jdoucími
    /// body po přímce. U cesty po mřížce jsou to všechny dlaždice cesty
    /// (sousedé), u letce jen start a cíl (<see cref="IsDirect"/>).
    /// Výsledek je čistá data (souřadnice, čísla) – jednotka si body trasy
    /// ukládá jako svůj stav (<see cref="GameWorld.Entity.Path"/>), který jde do hashe i snapshotu.
    /// </remarks>
    public sealed class PathResult
    {
        private PathResult(bool found, TileCoord requestedGoal, TileCoord goal, TileCoord[] waypoints, long cost, bool isDirect)
        {
            Found = found;
            RequestedGoal = requestedGoal;
            Goal = goal;
            Waypoints = waypoints;
            Cost = cost;
            IsDirect = isDirect;
        }

        /// <summary>
        /// True, pokud cesta existuje (aspoň k nejbližšímu dosažitelnému místu).
        /// False jen tehdy, když jednotka stojí na neprůchozí dlaždici.
        /// </summary>
        public bool Found { get; }

        /// <summary>Cíl, který hráč zadal.</summary>
        public TileCoord RequestedGoal { get; }

        /// <summary>
        /// Skutečný cíl cesty: <see cref="RequestedGoal"/>, nebo nejbližší
        /// dosažitelná dlaždice, když požadovaný cíl dosažitelný není.
        /// </summary>
        public TileCoord Goal { get; }

        /// <summary>True, pokud cesta vede přímo na požadovaný cíl.</summary>
        public bool ReachesRequestedGoal => Found && Goal == RequestedGoal;

        /// <summary>Body trasy od startu (včetně) po cíl (včetně). Prázdné, když cesta neexistuje.</summary>
        public IReadOnlyList<TileCoord> Waypoints { get; }

        /// <summary>
        /// Cena cesty v jednotkách <see cref="PathCostTable"/> (úměrná času chůze).
        /// U přímého letu 0 – letci cenu nepočítají.
        /// </summary>
        public long Cost { get; }

        /// <summary>True pro přímý let (způsob pohybu bez hledání cesty, např. air).</summary>
        public bool IsDirect { get; }

        /// <summary>Výsledek „cesta neexistuje“.</summary>
        internal static PathResult NotFound(TileCoord requestedGoal)
        {
            return new PathResult(false, requestedGoal, requestedGoal, Array.Empty<TileCoord>(), 0, false);
        }

        /// <summary>Cesta po mřížce.</summary>
        internal static PathResult GridPath(TileCoord requestedGoal, TileCoord goal, TileCoord[] waypoints, long cost)
        {
            return new PathResult(true, requestedGoal, goal, waypoints, cost, false);
        }

        /// <summary>Přímý let ze startu do cíle.</summary>
        internal static PathResult Direct(TileCoord start, TileCoord goal)
        {
            TileCoord[] waypoints = start == goal ? new[] { start } : new[] { start, goal };
            return new PathResult(true, goal, goal, waypoints, 0, true);
        }
    }
}
