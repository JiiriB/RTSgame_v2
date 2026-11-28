using System;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Flow field (vektorové pole proudění) ke společnému cíli: pro každou
    /// dlaždici oblasti cíle ví, kterým směrem je to k cíli nejlevněji
    /// a kolik to odtud stojí. Používá ho skupina jednotek se stejným cílem.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč flow field pro skupinu:</b> 200 jednotek poslaných na jedno místo
    /// by s A* znamenalo 200 hledání. Flow field se spočítá JEDNOU a každá
    /// jednotka si jen přečte směr na své dlaždici – O(1). Navíc jednotka,
    /// kterou kolize odstrčí z cesty, nemusí hledat novou cestu: na nové
    /// dlaždici má prostě nový směr. Pro jednu jednotku se nevyplatí (počítá
    /// se celá oblast) – tam je lepší <see cref="AStarSearch"/>.
    /// </para>
    /// <para>
    /// <b>Výpočet ve dvou krocích:</b>
    /// 1) Integrační pole: Dijkstrův algoritmus OD CÍLE – každá dlaždice dostane
    /// cenu nejlevnější cesty do cíle. Funguje to, protože hrany jsou symetrické
    /// (viz <see cref="PathCostTable"/>): cena z A do cíle = cena z cíle do A.
    /// 2) Směry: každá dlaždice ukáže na souseda s nejmenším
    /// „cena souseda + cena kroku“. Taková hodnota je přesně cena dlaždice,
    /// a protože každý krok stojí &gt; 0, jde se po směrech vždy do levnějších
    /// dlaždic – cyklus vzniknout nemůže a jednotka vždy dojde do cíle.
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy – Dijkstra projde celou oblast cíle,
    /// O(N log N) pro N dlaždic oblasti, a pole mají velikost mapy
    /// (1024 × 1024 → ~9 MB). Naměřeno (11/2026, Release): mapa 512 × 512,
    /// oblast 246 000 dlaždic ≈ 150 ms – víc než celý rozpočet kroku (20 ms)!
    /// Pro prototyp stačí; na velkých mapách se později
    /// pole rozdělí na sektory (HPA*): hrubá cesta přes sektory a jemné pole
    /// jen v sektorech, kudy skupina jde. API (dotaz na směr pro dlaždici)
    /// zůstane stejné.
    /// </para>
    /// <para>
    /// Odvozená data: flow field jde kdykoli spočítat znovu z mapy a cíle,
    /// proto se do snapshotu ukládá jen cíl skupiny (<see cref="GameWorld.MoveGroup"/>),
    /// ne pole – po načtení se pole spočítá znovu (<see cref="Pathfinder.RebuildFlowField"/>).
    /// </para>
    /// </remarks>
    public sealed class FlowField
    {
        /// <summary>Cena dlaždice, ze které se do cíle nedá dojít.</summary>
        public const long Unreachable = long.MaxValue;

        private readonly long[] cost;
        private readonly byte[] direction;

        private FlowField(int movementIndex, int width, int height, TileCoord requestedGoal, TileCoord goal, long[] cost, byte[] direction)
        {
            MovementIndex = movementIndex;
            Width = width;
            Height = height;
            RequestedGoal = requestedGoal;
            Goal = goal;
            this.cost = cost;
            this.direction = direction;
        }

        /// <summary>Způsob pohybu, pro který pole platí.</summary>
        public int MovementIndex { get; }

        /// <summary>Šířka mapy.</summary>
        public int Width { get; }

        /// <summary>Výška mapy.</summary>
        public int Height { get; }

        /// <summary>Cíl, který hráč zadal.</summary>
        public TileCoord RequestedGoal { get; }

        /// <summary>Skutečný cíl pole (nejbližší dosažitelné místo, když požadovaný cíl dosažitelný není).</summary>
        public TileCoord Goal { get; }

        /// <summary>True, pokud se z dlaždice dá po poli dojít do cíle.</summary>
        public bool HasRoute(TileCoord tile) => IsInside(tile) && cost[Index(tile)] != Unreachable;

        /// <summary>Cena nejlevnější cesty z dlaždice do cíle, nebo <see cref="Unreachable"/>.</summary>
        public long GetCost(TileCoord tile) => IsInside(tile) ? cost[Index(tile)] : Unreachable;

        /// <summary>
        /// Směr (<see cref="GridDirections"/>) z dlaždice k cíli, nebo
        /// <see cref="GridDirections.None"/> na cíli a na nedosažitelné dlaždici.
        /// </summary>
        public byte GetDirection(TileCoord tile) => IsInside(tile) ? direction[Index(tile)] : GridDirections.None;

        /// <summary>
        /// Další dlaždice na cestě k cíli.
        /// </summary>
        /// <returns>False na cíli a na dlaždici bez cesty.</returns>
        public bool TryGetNextTile(TileCoord tile, out TileCoord next)
        {
            byte dir = GetDirection(tile);
            if (dir == GridDirections.None)
            {
                next = tile;
                return false;
            }

            next = new TileCoord(tile.X + GridDirections.Dx(dir), tile.Y + GridDirections.Dy(dir));
            return true;
        }

        /// <summary>
        /// Spočítá flow field k cíli <paramref name="goal"/> (už vyřešenému
        /// na dosažitelnou průchozí dlaždici).
        /// </summary>
        internal static FlowField Build(Map map, PathCostTable costs, int movementIndex, TileCoord requestedGoal, TileCoord goal)
        {
            var grid = new MovementGrid(map, costs, movementIndex);
            int tileCount = map.Width * map.Height;
            var cost = new long[tileCount];
            var direction = new byte[tileCount];
            Array.Fill(cost, Unreachable);
            Array.Fill(direction, GridDirections.None);

            // 1) Integrační pole – Dijkstra od cíle.
            var open = new OpenSet();
            int goalIndex = grid.IndexOf(goal);
            cost[goalIndex] = 0;
            open.Push(0, 0, goalIndex);

            while (open.TryPop(out long popped, out int current))
            {
                // Lazy deletion: záznam s vyšší cenou, než je známá, je zastaralý.
                if (popped > cost[current])
                {
                    continue;
                }

                for (int dir = 0; dir < GridDirections.Count; dir++)
                {
                    if (!grid.TryStep(current, dir, out int neighbour, out long edgeCost))
                    {
                        continue;
                    }

                    long candidate = popped + edgeCost;
                    if (candidate < cost[neighbour])
                    {
                        cost[neighbour] = candidate;
                        open.Push(candidate, 0, neighbour);
                    }
                }
            }

            // 2) Směry. DETERMINISMUS: dlaždice v pevném pořadí, sousedé v pevném
            // pořadí, při shodě vyhrává první směr (rovné před šikmými).
            for (int tile = 0; tile < tileCount; tile++)
            {
                if (tile == goalIndex || cost[tile] == Unreachable)
                {
                    continue;
                }

                long best = Unreachable;
                byte bestDirection = GridDirections.None;
                for (int dir = 0; dir < GridDirections.Count; dir++)
                {
                    if (!grid.TryStep(tile, dir, out int neighbour, out long edgeCost) || cost[neighbour] == Unreachable)
                    {
                        continue;
                    }

                    long through = cost[neighbour] + edgeCost;
                    if (through < best)
                    {
                        best = through;
                        bestDirection = (byte)dir;
                    }
                }

                direction[tile] = bestDirection;
            }

            return new FlowField(movementIndex, map.Width, map.Height, requestedGoal, goal, cost, direction);
        }

        private bool IsInside(TileCoord tile) => (uint)tile.X < (uint)Width && (uint)tile.Y < (uint)Height;

        private int Index(TileCoord tile) => tile.Y * Width + tile.X;
    }
}
