using System;
using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Deterministický A* na mřížce s 8 směry a váženými hranami (cena podle
    /// terénu a způsobu pohybu). Hledá nejlevnější cestu pro JEDNU jednotku.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Princip A*:</b> každá dlaždice n má g(n) = známá cena ze startu
    /// a h(n) = odhad ceny do cíle (<see cref="PathCostTable.Heuristic"/>).
    /// Algoritmus vždy rozvine dlaždici s nejmenším f = g + h – tedy tu, přes
    /// kterou by vedla nejlevnější cesta, pokud je odhad dobrý. Rozvinutí =
    /// projdi sousedy a těm, ke kterým jsi našel levnější cestu, zapiš nové g
    /// a „rodiče“ (odkud se přišlo). Až se rozvine cíl, cesta se poskládá
    /// pozpátku přes rodiče. Protože h nikdy nepřeceňuje, je výsledek optimální.
    /// Bez h (h = 0) by to byl Dijkstrův algoritmus – správný, ale rozlévá se
    /// do všech stran; h ho „táhne“ k cíli.
    /// </para>
    /// <para>
    /// <b>Generační razítka:</b> pomocná pole (g, rodič, stav) mají velikost
    /// mapy (1024 × 1024 → ~13 MB). Alokovat je nebo mazat pro každé hledání
    /// by bylo pomalé. Místo toho má každé hledání své číslo (generaci)
    /// a hodnota v poli platí, jen když u ní je razítko aktuální generace.
    /// „Smazání“ celého pole = zvýšení jednoho čísla.
    /// </para>
    /// <para>
    /// DETERMINISMUS: (1) sousedé v pevném pořadí <see cref="GridDirections"/>;
    /// (2) fronta <see cref="OpenSet"/> s úplným pořadím (f, h, index);
    /// (3) při shodné ceně se rodič NEMĚNÍ (porovnání ostře menší).
    /// Pomocná pole a razítka výsledek neovlivní – jsou jen „cache“.
    /// </para>
    /// <para>
    /// Instance NENÍ stav simulace (nic se neukládá do hashe ani snapshotu)
    /// a není bezpečná pro více vláken – simulace je jednovláknová.
    /// </para>
    /// </remarks>
    internal sealed class AStarSearch
    {
        /// <summary>Rodič startovní dlaždice („odnikud“).</summary>
        private const int NoParent = -1;

        private readonly Map map;
        private readonly PathCostTable costs;
        private readonly OpenSet open = new OpenSet();

        /// <summary>Nejlepší známá cena ze startu (platí jen s razítkem v <see cref="seenStamp"/>).</summary>
        private readonly long[] bestCost;

        /// <summary>Odkud se na dlaždici přišlo nejlevněji.</summary>
        private readonly int[] parent;

        /// <summary>Generace, ve které dlaždice dostala cenu.</summary>
        private readonly int[] seenStamp;

        /// <summary>Generace, ve které byla dlaždice definitivně rozvinuta („uzavřený seznam“).</summary>
        private readonly int[] closedStamp;

        private int generation;

        /// <summary>Alokuje pomocná pole velikosti mapy.</summary>
        public AStarSearch(Map map, PathCostTable costs)
        {
            this.map = map;
            this.costs = costs;
            int tileCount = map.Width * map.Height;
            bestCost = new long[tileCount];
            parent = new int[tileCount];
            seenStamp = new int[tileCount];
            closedStamp = new int[tileCount];
        }

        /// <summary>Počet rozvinutých dlaždic v posledním hledání (pro testy a ladění výkonu).</summary>
        public int LastExpandedCount { get; private set; }

        /// <summary>
        /// Najde nejlevnější cestu ze <paramref name="start"/> do <paramref name="goal"/>.
        /// Obě dlaždice musí být ve stejné oblasti dosažitelnosti – to zajistí volající
        /// (<see cref="Pathfinder"/>); jinak by A* zbytečně prohledal celou oblast.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Nejbližší dosažitelné místo</b> (úkol 3.6, <paramref name="blocked"/> ≠ null):
        /// oblasti dosažitelnosti znají jen statický terén, takže cíl ve stejné
        /// oblasti může být odříznutý známými překážkami (budovy, ložiska).
        /// A* pak frontu vyčerpá, aniž by cíl rozvinul. Během hledání si proto
        /// pamatuje rozvinutou dlaždici s nejmenším odhadem h (nejblíž cíli)
        /// a v takovém případě vrátí cestu k ní – jednotka dojde co nejblíž.
        /// </para>
        /// <para>
        /// VÝKON: závisí na velikosti mapy – u odříznutého cíle se rozvine celá
        /// dosažitelná část oblasti (u 512 × 512 až ~260 000 dlaždic). Je to
        /// vzácný případ (cíl uzavřený překážkami); běžné hledání skončí u cíle.
        /// </para>
        /// <para>
        /// DETERMINISMUS: nejbližší dlaždice se vybírá ostrou nerovností
        /// v pořadí rozvíjení, které je samo deterministické.
        /// </para>
        /// </remarks>
        /// <param name="movementIndex">Způsob pohybu.</param>
        /// <param name="start">Výchozí dlaždice.</param>
        /// <param name="goal">Cílová dlaždice.</param>
        /// <param name="blocked">Známé překážky týmu, nebo null (jen terén – cesta pak existovat MUSÍ).</param>
        /// <param name="pathCost">Cena nalezené cesty.</param>
        /// <param name="reached">Konec cesty: <paramref name="goal"/>, nebo nejbližší dosažitelná dlaždice.</param>
        /// <returns>Body trasy, nebo null, když cesta neexistuje (jen bez překážek).</returns>
        public TileCoord[]? Find(int movementIndex, TileCoord start, TileCoord goal, int[]? blocked, out long pathCost, out TileCoord reached)
        {
            var grid = new MovementGrid(map, costs, movementIndex, blocked);
            int startIndex = grid.IndexOf(start);
            int goalIndex = grid.IndexOf(goal);
            NextGeneration();
            open.Clear();
            LastExpandedCount = 0;

            bestCost[startIndex] = 0;
            parent[startIndex] = NoParent;
            seenStamp[startIndex] = generation;
            long startH = Heuristic(movementIndex, startIndex, goal);
            open.Push(startH, startH, startIndex);
            int closest = startIndex;
            long closestH = startH;

            while (open.TryPop(out _, out int current))
            {
                // Lazy deletion: starší (dražší) záznam už rozvinuté dlaždice přeskoč.
                if (closedStamp[current] == generation)
                {
                    continue;
                }

                closedStamp[current] = generation;
                LastExpandedCount++;

                if (current == goalIndex)
                {
                    pathCost = bestCost[current];
                    reached = goal;
                    return Reconstruct(grid, goalIndex);
                }

                long currentH = Heuristic(movementIndex, current, goal);
                if (currentH < closestH)
                {
                    closest = current;
                    closestH = currentH;
                }

                long currentCost = bestCost[current];
                for (int direction = 0; direction < GridDirections.Count; direction++)
                {
                    if (!grid.TryStep(current, direction, out int neighbour, out long edgeCost)
                        || closedStamp[neighbour] == generation)
                    {
                        continue;
                    }

                    long candidate = currentCost + edgeCost;

                    // DETERMINISMUS: ostře menší – při shodě vyhrává dřívější nález.
                    if (seenStamp[neighbour] != generation || candidate < bestCost[neighbour])
                    {
                        seenStamp[neighbour] = generation;
                        bestCost[neighbour] = candidate;
                        parent[neighbour] = current;
                        long h = Heuristic(movementIndex, neighbour, goal);

                        // Při shodě f dostane přednost dlaždice blíž cíli (menší h):
                        // A* pak na otevřené ploše jde „rovnou za nosem“ a rozvine
                        // mnohem méně dlaždic.
                        open.Push(candidate + h, h, neighbour);
                    }
                }
            }

            if (blocked != null)
            {
                // Cíl je odříznutý známými překážkami → nejbližší dosažitelné místo.
                pathCost = bestCost[closest];
                reached = grid.CoordOf(closest);
                return Reconstruct(grid, closest);
            }

            pathCost = 0;
            reached = start;
            return null;
        }

        private long Heuristic(int movementIndex, int tile, TileCoord goal)
        {
            return costs.Heuristic(movementIndex, goal.X - tile % map.Width, goal.Y - tile / map.Width);
        }

        /// <summary>Poskládá cestu od cíle přes rodiče ke startu a otočí ji.</summary>
        private TileCoord[] Reconstruct(MovementGrid grid, int goalIndex)
        {
            var reversed = new List<TileCoord>();
            for (int tile = goalIndex; tile != NoParent; tile = parent[tile])
            {
                reversed.Add(grid.CoordOf(tile));
            }

            reversed.Reverse();
            return reversed.ToArray();
        }

        /// <summary>
        /// Zahájí novou generaci. Po ~2 miliardách hledání by číslo přeteklo
        /// a staré razítko by mohlo omylem vypadat jako aktuální – proto se pak
        /// pole jednou opravdu vymažou a počítá se znovu od 1.
        /// </summary>
        private void NextGeneration()
        {
            if (generation == int.MaxValue)
            {
                Array.Clear(seenStamp);
                Array.Clear(closedStamp);
                generation = 0;
            }

            generation++;
        }
    }
}
