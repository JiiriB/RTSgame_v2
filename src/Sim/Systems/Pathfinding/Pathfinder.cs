using System;
using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Vstupní bod hledání cesty pro jednu mapu: A* pro jednotlivce
    /// (<see cref="FindPath(int, TileCoord, TileCoord)"/>), flow field pro skupinu se stejným cílem
    /// (<see cref="BuildFlowField(int, TileCoord, IReadOnlyList{TileCoord})"/>). Rozhoduje podle způsobu pohybu:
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
    /// Pathfinder není stav simulace: drží jen tabulku cen a pomocná pole A* a flow fieldu.
    /// Mapa je neměnná, takže stejný dotaz dá vždy stejný výsledek – na
    /// každém počítači. Patří světu (jedna instance v odvozených datech pohybu
    /// <c>NavigationRuntime</c>); NESDÍLET
    /// mezi vlákny ani mezi souběžně běžícími simulacemi (pomocná pole A* a flow fieldu).
    /// </para>
    /// <para>
    /// Dynamické překážky (ložiska, budovy): hra volá interní přetížení se
    /// ZNALOSTÍ týmu (<c>blocked</c>) – pathfinder neví víc než hráč
    /// (CLAUDE.md, „Mlha války a znalost týmu“), takže tvar trasy neprozradí
    /// nic, co tým neviděl. Veřejná přetížení bez znalosti plánují jen podle
    /// terénu (testy, nástroje).
    /// </para>
    /// </remarks>
    public sealed class Pathfinder
    {
        private readonly Map map;
        private readonly AStarSearch search;
        private readonly FlowFieldBuilder flowFields;

        /// <summary>Připraví hledání cesty pro mapu (alokuje pomocná pole velikosti mapy).</summary>
        public Pathfinder(Map map)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            Costs = new PathCostTable(map.Movement);
            search = new AStarSearch(map, Costs);
            flowFields = new FlowFieldBuilder(map, Costs);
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
            return FindPath(movementIndex, start, goal, null);
        }

        /// <summary>
        /// Najde cestu podle znalosti týmu: známé překážky jsou neprůchozí; cíl
        /// na překážce nebo odříznutý překážkami se nahradí nejbližším
        /// dosažitelným místem.
        /// </summary>
        /// <param name="movementIndex">Index způsobu pohybu.</param>
        /// <param name="start">Dlaždice, na které jednotka stojí.</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <param name="blocked">Známé překážky týmu (ID objektu na dlaždici), nebo null.</param>
        internal PathResult FindPath(int movementIndex, TileCoord start, TileCoord goal, int[]? blocked)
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
                || !GoalResolver.TryResolve(map, blocked, movementIndex, region, goal, out TileCoord resolved))
            {
                return PathResult.NotFound(goal);
            }

            TileCoord[]? waypoints = search.Find(movementIndex, start, resolved, blocked, out long cost, out TileCoord reached);

            // Start i cíl jsou ve stejné oblasti, takže bez překážek cesta existovat
            // MUSÍ (s překážkami A* vrátí nejbližší dosažitelné místo).
            // Kdyby ne, je chyba v oblastech nebo v grafu – nahlas, ne potichu.
            if (waypoints == null)
            {
                throw new InvalidOperationException("A* nenašel cestu " + start + " → " + resolved + " uvnitř jedné oblasti.");
            }

            return PathResult.GridPath(goal, reached, waypoints, cost);
        }

        /// <summary>
        /// Spočítá flow field pro skupinu se společným cílem – jen tak daleko,
        /// aby pokryl dlaždice všech jednotek skupiny (předčasné ukončení Dijkstry).
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu skupiny (musí používat hledání cesty).</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <param name="unitTiles">
        /// Dlaždice jednotek skupiny (aspoň jedna). První je „referenční“: je-li
        /// cíl nedosažitelný, pole vede na nejbližší místo v JEJÍ oblasti.
        /// Jednotky v jiných oblastech (<see cref="FlowField.HasRoute"/> = false)
        /// musí hledat cestu samy.
        /// </param>
        /// <returns>Pole, nebo null, když referenční dlaždice je neprůchozí.</returns>
        /// <exception cref="InvalidOperationException">Pro způsob pohybu bez hledání cesty (air).</exception>
        public FlowField? BuildFlowField(int movementIndex, TileCoord goal, IReadOnlyList<TileCoord> unitTiles)
        {
            return BuildFlowField(movementIndex, goal, unitTiles, null);
        }

        /// <summary>
        /// Flow field pro skupinu podle znalosti týmu (známé překážky neprůchozí).
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu skupiny.</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <param name="unitTiles">Dlaždice jednotek skupiny, první je referenční.</param>
        /// <param name="blocked">Známé překážky týmu, nebo null.</param>
        internal FlowField? BuildFlowField(int movementIndex, TileCoord goal, IReadOnlyList<TileCoord> unitTiles, int[]? blocked)
        {
            if (unitTiles == null || unitTiles.Count == 0)
            {
                throw new ArgumentException("Skupina musí mít aspoň jednu jednotku.", nameof(unitTiles));
            }

            foreach (TileCoord tile in unitTiles)
            {
                EnsureInside(tile, nameof(unitTiles));
            }

            return Build(movementIndex, goal, unitTiles[0], unitTiles, blocked);
        }

        /// <summary>
        /// Spočítá ÚPLNÝ flow field (celá oblast cíle, bez předčasného ukončení).
        /// Pro testy (srovnání se zkráceným polem) a nástroje; hra používá
        /// přetížení se seznamem jednotek.
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu (musí používat hledání cesty).</param>
        /// <param name="goal">Požadovaný cíl.</param>
        /// <param name="referenceStart">Dlaždice, podle jejíž oblasti se řeší nedosažitelný cíl.</param>
        /// <returns>Pole, nebo null, když referenční dlaždice je neprůchozí.</returns>
        /// <exception cref="InvalidOperationException">Pro způsob pohybu bez hledání cesty (air).</exception>
        public FlowField? BuildFlowField(int movementIndex, TileCoord goal, TileCoord referenceStart)
        {
            EnsureInside(referenceStart, nameof(referenceStart));
            return Build(movementIndex, goal, referenceStart, Array.Empty<TileCoord>(), null);
        }

        /// <summary>
        /// Spočítá flow field znovu pro už vyřešený cíl a limit ceny (uložené ve
        /// skupině pohybu). Používá se po načtení hry: pole se neukládá, ale ze
        /// stejné mapy, cíle a limitu vyjde bit po bitu stejně – spočítané jsou
        /// přesně dlaždice s cenou ≤ <paramref name="costLimit"/>.
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu skupiny.</param>
        /// <param name="requestedGoal">Cíl zadaný hráčem.</param>
        /// <param name="goal">Skutečný (dosažitelný, průchozí) cíl pole.</param>
        /// <param name="costLimit">Limit ceny z <see cref="FlowField.CostLimit"/>.</param>
        /// <param name="blocked">
        /// Známé překážky týmu skupiny – AKTUÁLNÍ znalost. Pole se proto musí
        /// přepočítat hned, jak se znalost v jeho okolí změní (viz
        /// <c>KnowledgeReplanner</c>); jinak by po načtení hry vyšlo jinak.
        /// </param>
        internal FlowField RebuildFlowField(int movementIndex, TileCoord requestedGoal, TileCoord goal, long costLimit, int[]? blocked)
        {
            return flowFields.Build(movementIndex, requestedGoal, goal, Array.Empty<TileCoord>(), costLimit, blocked);
        }

        /// <summary>Společná část obou variant: kontrola, vyřešení cíle, výpočet.</summary>
        private FlowField? Build(int movementIndex, TileCoord goal, TileCoord referenceStart, IReadOnlyList<TileCoord> unitTiles, int[]? blocked)
        {
            EnsureInside(goal, nameof(goal));

            if (!map.Movement.MovementTypes[movementIndex].UsesPathfinding)
            {
                throw new InvalidOperationException("Způsob pohybu \"" + map.Movement.MovementTypes[movementIndex].Id + "\" letí přímo a flow field nepoužívá.");
            }

            int region = map.Regions.GetRegion(movementIndex, referenceStart);
            if (region == ReachabilityRegions.NoRegion
                || !GoalResolver.TryResolve(map, blocked, movementIndex, region, goal, out TileCoord resolved))
            {
                return null;
            }

            return flowFields.Build(movementIndex, goal, resolved, unitTiles, FlowField.NoLimit, blocked);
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
