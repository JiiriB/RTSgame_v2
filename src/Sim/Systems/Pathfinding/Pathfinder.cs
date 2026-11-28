using System;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Vstupní bod hledání cesty pro jednu mapu: A* pro jednotlivce
    /// (<see cref="FindPath"/>), flow field pro skupinu se stejným cílem
    /// (<see cref="BuildFlowField"/>). Rozhoduje podle způsobu pohybu:
    /// ground / naval / hybrid hledají cestu, air letí přímo.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Postup pro každý dotaz:
    /// 1) Oblast dosažitelnosti startu (<see cref="ReachabilityRegions"/>, O(1)).
    /// 2) Je cíl ve stejné oblasti? Ne → nahradit nejbližší dosažitelnou dlaždicí
    ///    (<see cref="GoalResolver"/>) – bez prohledávání celé mapy.
    /// 3) Teprve teď A* / Dijkstra – a ten má jistotu, že cestu najde.
    /// </para>
    /// <para>
    /// Hledání cesty je pro každý způsob pohybu ZVLÁŠŤ: každý vidí jiný graf
    /// (mělká voda je pro ground 2× dražší, pro hybrid ne; souš je pro naval
    /// neprůchozí). Proto se způsob pohybu předává do každého dotazu.
    /// </para>
    /// <para>
    /// Pathfinder není stav simulace: drží jen tabulku cen a pomocná pole A*.
    /// Mapa je neměnná, takže stejný dotaz dá vždy stejný výsledek – na
    /// každém počítači. Patří světu (jedna instance v odvozených datech pohybu
    /// <c>NavigationRuntime</c>); NESDÍLET
    /// mezi vlákny ani mezi souběžně běžícími simulacemi (pomocná pole A*).
    /// Budovy (úkol 4.2) zatím neblokují.
    /// </para>
    /// </remarks>
    public sealed class Pathfinder
    {
        private readonly Map map;
        private readonly AStarSearch search;

        /// <summary>Připraví hledání cesty pro mapu (alokuje pomocná pole velikosti mapy).</summary>
        public Pathfinder(Map map)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            Costs = new PathCostTable(map.Movement);
            search = new AStarSearch(map, Costs);
        }

        /// <summary>Tabulka cen pohybu odvozená z <c>movement.json</c>.</summary>
        public PathCostTable Costs { get; }

        /// <summary>Počet dlaždic rozvinutých posledním A* (pro testy a měření výkonu).</summary>
        public int LastExpandedCount => search.LastExpandedCount;

        /// <summary>
        /// Najde cestu pro jednu jednotku se způsobem pohybu <paramref name="movementIndex"/>.
        /// </summary>
        /// <param name="movementIndex">Index způsobu pohybu v <see cref="Data.MovementRules.MovementTypes"/>.</param>
        /// <param name="start">Dlaždice, na které jednotka stojí.</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <returns>
        /// Cesta k cíli; když je cíl nedosažitelný (jiná oblast, neprůchozí dlaždice),
        /// cesta k nejbližšímu dosažitelnému místu (<see cref="PathResult.Goal"/>).
        /// Nenalezeno jen tehdy, když jednotka sama stojí na neprůchozí dlaždici.
        /// </returns>
        /// <exception cref="ArgumentOutOfRangeException">Pro start nebo cíl mimo mapu.</exception>
        public PathResult FindPath(int movementIndex, TileCoord start, TileCoord goal)
        {
            EnsureInside(start, nameof(start));
            EnsureInside(goal, nameof(goal));

            if (!map.Movement.MovementTypes[movementIndex].UsesPathfinding)
            {
                // Létající jednotky: přímý let, terén ani budovy je neomezují.
                return PathResult.Direct(start, goal);
            }

            int region = map.Regions.GetRegion(movementIndex, start);
            if (region == ReachabilityRegions.NoRegion
                || !GoalResolver.TryResolve(map, movementIndex, region, goal, out TileCoord resolved))
            {
                return PathResult.NotFound(goal);
            }

            TileCoord[]? waypoints = search.Find(movementIndex, start, resolved, out long cost);

            // Start i cíl jsou ve stejné oblasti, takže cesta existovat MUSÍ.
            // Kdyby ne, je chyba v oblastech nebo v grafu – nahlas, ne potichu.
            if (waypoints == null)
            {
                throw new InvalidOperationException("A* nenašel cestu " + start + " → " + resolved + " uvnitř jedné oblasti.");
            }

            return PathResult.GridPath(goal, resolved, waypoints, cost);
        }

        /// <summary>
        /// Spočítá flow field pro skupinu se společným cílem.
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu skupiny (musí používat hledání cesty).</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <param name="referenceStart">
        /// Dlaždice některé jednotky skupiny. Je-li cíl nedosažitelný, pole vede
        /// na nejbližší místo v JEJÍ oblasti. Jednotky v jiných oblastech
        /// (<see cref="FlowField.HasRoute"/> = false) musí hledat cestu samy.
        /// </param>
        /// <returns>Pole, nebo null, když referenční dlaždice je neprůchozí.</returns>
        /// <exception cref="InvalidOperationException">Pro způsob pohybu bez hledání cesty (air).</exception>
        public FlowField? BuildFlowField(int movementIndex, TileCoord goal, TileCoord referenceStart)
        {
            EnsureInside(goal, nameof(goal));
            EnsureInside(referenceStart, nameof(referenceStart));

            if (!map.Movement.MovementTypes[movementIndex].UsesPathfinding)
            {
                throw new InvalidOperationException("Způsob pohybu \"" + map.Movement.MovementTypes[movementIndex].Id + "\" letí přímo a flow field nepoužívá.");
            }

            int region = map.Regions.GetRegion(movementIndex, referenceStart);
            if (region == ReachabilityRegions.NoRegion
                || !GoalResolver.TryResolve(map, movementIndex, region, goal, out TileCoord resolved))
            {
                return null;
            }

            return FlowField.Build(map, Costs, movementIndex, goal, resolved);
        }

        /// <summary>
        /// Spočítá flow field znovu pro už vyřešený cíl (uložený ve skupině
        /// pohybu). Používá se po načtení hry: pole se neukládá, ale ze stejné
        /// mapy a stejného cíle vyjde bit po bitu stejně.
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu skupiny.</param>
        /// <param name="requestedGoal">Cíl zadaný hráčem.</param>
        /// <param name="goal">Skutečný (dosažitelný, průchozí) cíl pole.</param>
        internal FlowField RebuildFlowField(int movementIndex, TileCoord requestedGoal, TileCoord goal)
        {
            return FlowField.Build(map, Costs, movementIndex, requestedGoal, goal);
        }

        private void EnsureInside(TileCoord tile, string paramName)
        {
            if (!map.IsInside(tile))
            {
                throw new ArgumentOutOfRangeException(paramName, "Dlaždice " + tile + " je mimo mapu.");
            }
        }
    }
}
