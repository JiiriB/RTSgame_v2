using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Flow field (vektorové pole proudění) ke společnému cíli: pro každou
    /// SPOČÍTANOU dlaždici ví, kterým směrem je to k cíli nejlevněji
    /// a kolik to odtud stojí. Používá ho skupina jednotek se stejným cílem.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč flow field pro skupinu:</b> 200 jednotek poslaných na jedno místo
    /// by s A* znamenalo 200 hledání. Flow field se spočítá JEDNOU a každá
    /// jednotka si jen přečte směr na své dlaždici – O(1). Navíc jednotka,
    /// kterou kolize odstrčí z cesty, nemusí hledat novou cestu: na nové
    /// dlaždici má prostě nový směr. Pro jednu jednotku se nevyplatí – tam je
    /// lepší <see cref="AStarSearch"/>.
    /// </para>
    /// <para>
    /// <b>Výpočet</b> (podrobně v <see cref="FlowFieldBuilder"/>):
    /// 1) Integrační pole: Dijkstrův algoritmus OD CÍLE – každá dlaždice dostane
    /// cenu nejlevnější cesty do cíle. Funguje to, protože hrany jsou symetrické
    /// (viz <see cref="PathCostTable"/>): cena z A do cíle = cena z cíle do A.
    /// Výpočet skončí, jakmile má ceny všech dlaždic jednotek skupiny
    /// (úkol 3.3) – spočítané jsou pak právě dlaždice s cenou ≤ <see cref="CostLimit"/>.
    /// 2) Směry: každá dlaždice ukáže na souseda s nejmenším
    /// „cena souseda + cena kroku“. Taková hodnota je přesně cena dlaždice,
    /// a protože každý krok stojí &gt; 0, jde se po směrech vždy do levnějších
    /// (a tedy také spočítaných) dlaždic – cyklus vzniknout nemůže a jednotka
    /// vždy dojde do cíle.
    /// </para>
    /// <para>
    /// <b>Mimo spočítanou oblast</b> (jednotku sem vytlačilo odpuzování,
    /// nebo stála v jiné oblasti dosažitelnosti) pole cestu nezná
    /// (<see cref="HasRoute"/> = false) a jednotka přejde na záložní A*
    /// (<see cref="MovementSystem"/>).
    /// </para>
    /// <para>
    /// Pole se ukládá jen v obdélníku kolem spočítaných dlaždic – malá skupina
    /// blízko cíle zabere pár kB místo pole velikosti mapy.
    /// </para>
    /// <para>
    /// Odvozená data: flow field jde kdykoli spočítat znovu z mapy, cíle
    /// a limitu ceny, proto se do snapshotu ukládá jen skupina
    /// (<see cref="GameWorld.MoveGroup"/>: cíl a <see cref="CostLimit"/>),
    /// ne pole – po načtení se spočítá znovu (<see cref="Pathfinder.RebuildFlowField"/>).
    /// </para>
    /// </remarks>
    public sealed class FlowField
    {
        /// <summary>Cena dlaždice, ze které se do cíle nedá dojít (nebo která není spočítaná).</summary>
        public const long Unreachable = long.MaxValue;

        /// <summary>Limit ceny „bez omezení“ – Dijkstra projde celou oblast cíle.</summary>
        public const long NoLimit = long.MaxValue;

        private readonly int originX;
        private readonly int originY;
        private readonly int boxWidth;
        private readonly int boxHeight;
        private readonly long[] cost;
        private readonly byte[] direction;

        /// <summary>Vytvoří pole. Volá jen <see cref="FlowFieldBuilder"/>.</summary>
        internal FlowField(
            int movementIndex,
            int originX,
            int originY,
            int boxWidth,
            int boxHeight,
            TileCoord requestedGoal,
            TileCoord goal,
            long costLimit,
            int settledCount,
            long[] cost,
            byte[] direction)
        {
            MovementIndex = movementIndex;
            this.originX = originX;
            this.originY = originY;
            this.boxWidth = boxWidth;
            this.boxHeight = boxHeight;
            RequestedGoal = requestedGoal;
            Goal = goal;
            CostLimit = costLimit;
            SettledCount = settledCount;
            this.cost = cost;
            this.direction = direction;
        }

        /// <summary>Způsob pohybu, pro který pole platí.</summary>
        public int MovementIndex { get; }

        /// <summary>Cíl, který hráč zadal.</summary>
        public TileCoord RequestedGoal { get; }

        /// <summary>Skutečný cíl pole (nejbližší dosažitelné místo, když požadovaný cíl dosažitelný není).</summary>
        public TileCoord Goal { get; }

        /// <summary>
        /// Nejvyšší cena spočítané dlaždice: pole zná cestu PRÁVĚ z dlaždic
        /// s cenou ≤ tento limit. Patří do stavu skupiny (<see cref="GameWorld.MoveGroup.CostLimit"/>).
        /// </summary>
        public long CostLimit { get; }

        /// <summary>Počet spočítaných dlaždic (vybraných Dijkstrou) – pro testy a měření výkonu.</summary>
        public int SettledCount { get; }

        /// <summary>True, pokud se z dlaždice dá po poli dojít do cíle (dlaždice je spočítaná).</summary>
        public bool HasRoute(TileCoord tile) => GetCost(tile) != Unreachable;

        /// <summary>Cena nejlevnější cesty z dlaždice do cíle, nebo <see cref="Unreachable"/> mimo spočítanou oblast.</summary>
        public long GetCost(TileCoord tile) => TryGetBoxIndex(tile, out int index) ? cost[index] : Unreachable;

        /// <summary>
        /// Směr (<see cref="GridDirections"/>) z dlaždice k cíli, nebo
        /// <see cref="GridDirections.None"/> na cíli a mimo spočítanou oblast.
        /// </summary>
        public byte GetDirection(TileCoord tile) => TryGetBoxIndex(tile, out int index) ? direction[index] : GridDirections.None;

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
        /// Leží dlaždice v obdélníku spočítaných dlaždic pole, rozšířeném
        /// o <paramref name="margin"/> na každou stranu?
        /// </summary>
        /// <remarks>
        /// Používá se při změně znalosti týmu (úkol 3.6): změna průchodnosti
        /// dlaždice může pole ovlivnit, jen když dlaždice je spočítaná nebo
        /// s některou spočítanou sousedí (nová hrana nebo roh šikmého kroku –
        /// rohové dlaždice šikmého kroku sousedí s oběma jeho konci). Dlaždice
        /// dál od spočítaných má cenu nad limitem a cesty v poli nezmění.
        /// Obdélník je hrubší než přesná množina, ale přepočítat zbytečně je
        /// jen pomalejší, nikdy chybné.
        /// </remarks>
        public bool IsNearBox(TileCoord tile, int margin)
        {
            return tile.X >= originX - margin && tile.X < originX + boxWidth + margin
                && tile.Y >= originY - margin && tile.Y < originY + boxHeight + margin;
        }

        /// <summary>Index dlaždice v uloženém obdélníku; false mimo něj.</summary>
        private bool TryGetBoxIndex(TileCoord tile, out int index)
        {
            int x = tile.X - originX;
            int y = tile.Y - originY;
            if ((uint)x >= (uint)boxWidth || (uint)y >= (uint)boxHeight)
            {
                index = -1;
                return false;
            }

            index = y * boxWidth + x;
            return true;
        }
    }
}
