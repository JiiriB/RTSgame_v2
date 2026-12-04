using System;
using System.Collections.Generic;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Počítá flow fieldy (<see cref="FlowField"/>): Dijkstrův algoritmus od
    /// cíle s PŘEDČASNÝM UKONČENÍM, jakmile má spočítané dlaždice všech
    /// jednotek skupiny. Drží pomocná pole velikosti mapy, která se mezi
    /// výpočty znovu používají.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč smí Dijkstra skončit dřív.</b> Dijkstra vybírá dlaždice z fronty
    /// v NEKLESAJÍCÍM pořadí ceny. Ve chvíli, kdy je dlaždice vybrána, je její
    /// cena konečná – žádná levnější cesta už neexistuje (všechny levnější
    /// dlaždice byly vybrány dřív). Jakmile jsou vybrané dlaždice všech jednotek,
    /// jednotky mají vše, co potřebují: z každé jejich dlaždice vede pole jen do
    /// LEVNĚJŠÍCH dlaždic, a ty jsou spočítané také. Zbytek mapy by se počítal
    /// zbytečně – u skupiny 20 dlaždic od cíle je to 99 % práce.
    /// </para>
    /// <para>
    /// <b>Hranice oblasti = cena, ne počet kroků.</b> Po vybrání poslední
    /// jednotky se dokončí celá „hladina“ stejné ceny: spočítané jsou PŘESNĚ
    /// všechny dlaždice s cenou ≤ <see cref="FlowField.CostLimit"/>.
    /// Kdyby výpočet skončil hned po poslední jednotce, záleželo by na tom,
    /// v jakém pořadí fronta vydala dlaždice se stejnou cenou. Takhle je oblast
    /// daná jen cílem a limitem – a ty se ukládají do stavu (<see cref="MoveGroup"/>),
    /// takže po načtení hry vyjde přepočítané pole bit po bitu stejně.
    /// </para>
    /// <para>
    /// <b>Směry se počítají hned při výběru dlaždice z fronty</b> – v tu chvíli
    /// mají všichni levnější sousedé konečnou cenu (žádný druhý průchod mapou).
    /// </para>
    /// <para>
    /// <b>Proč jsou směry ve zkráceném poli stejné jako v úplném.</b> Směr
    /// dlaždice T ukazuje na souseda s nejmenší „cenou souseda + cenou kroku“
    /// a toto minimum je přesně cena T. Sousedé, kteří ho dosahují, jsou
    /// LEVNĚJŠÍ než T, takže jsou spočítaní. Nespočítaný soused má cenu
    /// &gt; limit ≥ cena T a s kladnou cenou kroku minimum dosáhnout nemůže.
    /// Kandidáti na směr (i jejich pořadí při shodě) jsou tedy v obou polích
    /// stejní.
    /// </para>
    /// <para>
    /// <b>Úklid jen dotčených dlaždic:</b> pomocné pole cen má velikost mapy
    /// a mezi výpočty je celé „nedosažitelné“. Každá dlaždice, které výpočet
    /// poprvé zapíše cenu, se zapamatuje v seznamu <see cref="touched"/> a na konci
    /// se vrátí zpět – úklid stojí jen tolik, kolik dlaždic výpočet opravdu
    /// navštívil, ne celou mapu. (Zkoušeno i s generačními razítky jako
    /// v <see cref="AStarSearch"/>: v nejžhavější smyčce to znamená čtení
    /// druhého pole a úplné pole bylo o ~25 % pomalejší.)
    /// Výsledné pole si uloží jen obdélník kolem spočítaných dlaždic.
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy jen v nejhorším případě – Dijkstra
    /// projde dlaždice s cenou do nejvzdálenější jednotky, O(N log N).
    /// Skupina rozptýlená po celé mapě tak pořád projde celou oblast. Pomocná
    /// pole mají velikost mapy (alokují se jednou na svět).
    /// Naměřeno (12/2026, Release, <c>tools/Benchmark</c>, mapa 512 × 512,
    /// skupina 100 jednotek): ~20 dlaždic od cíle 0,7 ms (dřív 63 ms),
    /// ~150 dlaždic 11 ms (64 ms), rozptýlená po mapě 61 ms (66 ms),
    /// 8 hráčů naráz na protější starty 437 ms (459 ms). Nejhorší případ
    /// se tedy do rozpočtu kroku 20 ms NEVEJDE – řešením je až HPA*
    /// (sektory) nebo rozložení výpočtu do více kroků.
    /// </para>
    /// <para>
    /// Není stav simulace a není bezpečný pro více vláken (sdílená pomocná pole).
    /// </para>
    /// </remarks>
    internal sealed class FlowFieldBuilder
    {
        private readonly Map map;
        private readonly PathCostTable costs;
        private readonly OpenSet open = new OpenSet();

        /// <summary>Cena dlaždice; mezi výpočty všude <see cref="FlowField.Unreachable"/>.</summary>
        private readonly long[] cost;

        /// <summary>
        /// Směr spočítané dlaždice (zapisuje se při jejím výběru z fronty).
        /// Čte se jen pro spočítané dlaždice, takže úklid nepotřebuje.
        /// </summary>
        private readonly byte[] direction;

        /// <summary>True = dlaždice jednotky skupiny, na kterou se čeká (mezi výpočty všude false).</summary>
        private readonly bool[] isTarget;

        /// <summary>Dlaždice, kterým výpočet zapsal cenu – na konci se uklidí.</summary>
        private readonly List<int> touched = new List<int>();

        /// <summary>Dlaždice jednotek označené v <see cref="isTarget"/> – na konci se uklidí.</summary>
        private readonly List<int> targets = new List<int>();

        /// <summary>Spočítané (z fronty vybrané) dlaždice v pořadí výběru.</summary>
        private readonly List<int> settled = new List<int>();

        /// <summary>Alokuje pomocná pole velikosti mapy.</summary>
        public FlowFieldBuilder(Map map, PathCostTable costs)
        {
            this.map = map;
            this.costs = costs;
            int tileCount = map.Width * map.Height;
            cost = new long[tileCount];
            isTarget = new bool[tileCount];
            direction = new byte[tileCount];
            Array.Fill(cost, FlowField.Unreachable);
        }

        /// <summary>
        /// Spočítá flow field k cíli <paramref name="goal"/> (už vyřešenému
        /// na dosažitelnou průchozí dlaždici).
        /// </summary>
        /// <param name="movementIndex">Způsob pohybu.</param>
        /// <param name="requestedGoal">Cíl zadaný hráčem (jen se uloží do pole).</param>
        /// <param name="goal">Skutečný cíl pole.</param>
        /// <param name="unitTiles">
        /// Dlaždice jednotek skupiny. Výpočet skončí, až budou všechny spočítané.
        /// Dlaždice, které spočítat nejde (jiná oblast, neprůchozí), se ignorují.
        /// Prázdný seznam = výpočet podle <paramref name="knownLimit"/>.
        /// </param>
        /// <param name="knownLimit">
        /// Hotový limit ceny (přepočet po načtení hry), nebo
        /// <see cref="FlowField.NoLimit"/> = limit určí jednotky, resp. úplné pole,
        /// když žádné jednotky nejsou zadány.
        /// </param>
        /// <param name="blocked">
        /// Známé překážky týmu, nebo null. Dlaždice jednotky se známou překážkou
        /// se ignoruje stejně jako neprůchozí terén (pole by se k ní nedostalo
        /// a výpočet by zbytečně prošel celou oblast); taková jednotka dostane
        /// záložní A*, který z překážky umí vyjít.
        /// </param>
        public FlowField Build(int movementIndex, TileCoord requestedGoal, TileCoord goal, IReadOnlyList<TileCoord> unitTiles, long knownLimit, int[]? blocked)
        {
            var grid = new MovementGrid(map, costs, movementIndex, blocked);
            settled.Clear();
            open.Clear();

            // Dlaždice jednotek, na které se čeká. Každá se počítá jen jednou
            // (víc jednotek na jedné dlaždici), nespočítatelné se přeskočí.
            int remaining = 0;
            foreach (TileCoord tile in unitTiles)
            {
                if (!map.IsInside(tile) || !grid.IsOpen(grid.IndexOf(tile))
                    || !map.Regions.AreConnected(movementIndex, tile, goal))
                {
                    continue;
                }

                int index = grid.IndexOf(tile);
                if (!isTarget[index])
                {
                    isTarget[index] = true;
                    targets.Add(index);
                    remaining++;
                }
            }

            long limit = knownLimit;

            // 1) Integrační pole – Dijkstra od cíle.
            int goalIndex = grid.IndexOf(goal);
            SetCost(goalIndex, 0);
            open.Push(0, 0, goalIndex);

            while (open.TryPop(out long popped, out int current))
            {
                // Lazy deletion: záznam s vyšší cenou, než je známá, je zastaralý.
                if (popped > cost[current])
                {
                    continue;
                }

                // Předčasné ukončení: první dlaždice NAD limitem – vše s cenou
                // ≤ limit už je vybrané (fronta vydává ceny vzestupně).
                if (popped > limit)
                {
                    break;
                }

                settled.Add(current);
                if (remaining > 0 && isTarget[current])
                {
                    remaining--;
                    if (remaining == 0)
                    {
                        // Poslední jednotka – limit je její cena. Dokončí se ještě
                        // dlaždice se STEJNOU cenou (viz poznámka u třídy).
                        limit = popped;
                    }
                }

                // Jeden průchod sousedy dělá dvě věci:
                // a) SMĚR vybrané dlaždice – soused s nejmenší „cena + krok“.
                //    Kandidáti jsou jen sousedé LEVNĚJŠÍ než ona: ti už jsou vybraní
                //    a jejich cena je konečná. Dražší soused minimum (= cenu této
                //    dlaždice) dosáhnout nemůže, takže výsledek je stejný, jako
                //    kdyby se směry počítaly až nad hotovým polem.
                //    DETERMINISMUS: sousedé v pevném pořadí, při shodě vyhrává
                //    první směr (ostře menší) – rovné před šikmými.
                // b) RELAXACE – sousedům, ke kterým vede levnější cesta, zapiš cenu.
                long best = FlowField.Unreachable;
                byte bestDirection = GridDirections.None;
                for (int dir = 0; dir < GridDirections.Count; dir++)
                {
                    if (!grid.TryStep(current, dir, out int neighbour, out long edgeCost))
                    {
                        continue;
                    }

                    long neighbourCost = cost[neighbour];
                    if (neighbourCost < popped && neighbourCost + edgeCost < best)
                    {
                        best = neighbourCost + edgeCost;
                        bestDirection = (byte)dir;
                    }

                    long candidate = popped + edgeCost;
                    if (candidate < neighbourCost)
                    {
                        SetCost(neighbour, candidate);
                        open.Push(candidate, 0, neighbour);
                    }
                }

                // Cíl (cena 0) levnějšího souseda nemá → None, jak má být.
                direction[current] = bestDirection;
            }

            // Uložený limit = cena POSLEDNÍ vybrané dlaždice (= nejvyšší, fronta
            // vydává ceny vzestupně). Při ukončení podle jednotek je to přímo
            // limit; když se fronta vyprázdnila dřív (spočítaná celá oblast,
            // nebo úplné pole bez limitu), je to cena nejdražší dlaždice oblasti.
            // Přepočet se stejným limitem tak vždy spočítá tutéž množinu dlaždic.
            // (Cíl je vybrán vždy, seznam tedy nikdy není prázdný.)
            limit = cost[settled[settled.Count - 1]];

            FlowField field = CreateField(movementIndex, requestedGoal, goal, limit);
            CleanUp();
            return field;
        }

        /// <summary>
        /// 2) Uložení výsledku: ceny a směry spočítaných dlaždic se zkopírují
        /// do obdélníku, který je všechny obsahuje.
        /// </summary>
        private FlowField CreateField(int movementIndex, TileCoord requestedGoal, TileCoord goal, long limit)
        {
            int width = map.Width;
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            foreach (int tile in settled)
            {
                int x = tile % width;
                int y = tile / width;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }

            int boxWidth = maxX - minX + 1;
            int boxHeight = maxY - minY + 1;
            var fieldCost = new long[boxWidth * boxHeight];
            var fieldDirection = new byte[boxWidth * boxHeight];
            Array.Fill(fieldCost, FlowField.Unreachable);
            Array.Fill(fieldDirection, GridDirections.None);

            // Nespočítané dlaždice v obdélníku zůstanou „bez cesty“ (Unreachable,
            // None) – i ty, které mají v pomocném poli jen dočasný odhad ceny.
            foreach (int tile in settled)
            {
                int boxIndex = (tile / width - minY) * boxWidth + (tile % width - minX);
                fieldCost[boxIndex] = cost[tile];
                fieldDirection[boxIndex] = direction[tile];
            }

            return new FlowField(movementIndex, minX, minY, boxWidth, boxHeight, requestedGoal, goal, limit, settled.Count, fieldCost, fieldDirection);
        }

        /// <summary>Zapíše cenu; při prvním zápisu si dlaždici zapamatuje pro úklid.</summary>
        private void SetCost(int tile, long value)
        {
            if (cost[tile] == FlowField.Unreachable)
            {
                touched.Add(tile);
            }

            cost[tile] = value;
        }

        /// <summary>
        /// Vrátí pomocná pole do výchozího stavu (vše nedosažitelné, žádné jednotky).
        /// Kde se dělají chyby: zapomenutý úklid by do dalšího výpočtu „prosákl“
        /// starými cenami – výsledek by pak závisel na historii výpočtů.
        /// </summary>
        private void CleanUp()
        {
            foreach (int tile in touched)
            {
                cost[tile] = FlowField.Unreachable;
            }

            foreach (int tile in targets)
            {
                isTarget[tile] = false;
            }

            touched.Clear();
            targets.Clear();
        }
    }
}
