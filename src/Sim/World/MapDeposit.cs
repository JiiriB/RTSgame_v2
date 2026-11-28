namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Počáteční ložisko suroviny tak, jak je zapsané v souboru mapy
    /// (sekce <c>[deposits]</c>). Je to STATICKÝ popis mapy – během hry
    /// se nemění. Živé ložisko s ubývající zásobou je
    /// <see cref="ResourceDeposit"/> ve <see cref="World"/>.
    /// </summary>
    public sealed class MapDeposit
    {
        /// <summary>Vytvoří popis ložiska.</summary>
        public MapDeposit(string resourceId, TileCoord tile, int amount)
        {
            ResourceId = resourceId;
            Tile = tile;
            Amount = amount;
        }

        /// <summary>Id suroviny z <c>resources.json</c>, např. <c>stone</c>.</summary>
        public string ResourceId { get; }

        /// <summary>Dlaždice, na které ložisko leží.</summary>
        public TileCoord Tile { get; }

        /// <summary>Počáteční zásoba suroviny.</summary>
        public int Amount { get; }
    }
}
