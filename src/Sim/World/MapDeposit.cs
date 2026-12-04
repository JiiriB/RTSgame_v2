using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Počáteční ložisko suroviny tak, jak je zapsané v souboru mapy
    /// (sekce <c>[deposits]</c>, řádek „typ x y“). Je to STATICKÝ popis mapy –
    /// během hry se nemění. Živé ložisko s ubývající zásobou je
    /// <see cref="ResourceDeposit"/> ve <see cref="World"/>.
    /// </summary>
    public sealed class MapDeposit
    {
        /// <summary>Vytvoří popis ložiska.</summary>
        public MapDeposit(DepositTypeDef type, TileCoord origin)
        {
            Type = type;
            Origin = origin;
        }

        /// <summary>Typ ložiska (surovina, velikost, počáteční množství) z <c>deposits.json</c>.</summary>
        public DepositTypeDef Type { get; }

        /// <summary>Levý horní roh ložiska (dlaždice s nejmenším X a Y).</summary>
        public TileCoord Origin { get; }

        /// <summary>Id suroviny z <c>resources.json</c>, např. <c>stone</c>.</summary>
        public string ResourceId => Type.ResourceId;

        /// <summary>Počáteční zásoba suroviny (z typu).</summary>
        public int Amount => Type.Amount;
    }
}
