using System;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Počáteční ložisko suroviny tak, jak je zapsané v souboru mapy
    /// (sekce <c>[deposits]</c>, řádek „typ x y [zásoba]“). Je to STATICKÝ popis
    /// mapy – během hry se nemění. Živé ložisko s ubývající zásobou je
    /// <see cref="ResourceDeposit"/> ve <see cref="World"/>.
    /// </summary>
    public sealed class MapDeposit
    {
        /// <summary>Vytvoří popis ložiska se zásobou podle typu.</summary>
        public MapDeposit(DepositTypeDef type, TileCoord origin)
            : this(type, origin, (type ?? throw new ArgumentNullException(nameof(type))).Amount)
        {
        }

        /// <summary>
        /// Vytvoří popis ložiska se zásobou <paramref name="amount"/>, kterou
        /// mapa přepsala výchozí zásobu typu (CLAUDE.md, „Ložiska surovin“).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro zásobu mimo 1 až <see cref="DataLimits.MaxResourceAmount"/>.</exception>
        public MapDeposit(DepositTypeDef type, TileCoord origin, int amount)
        {
            if (amount < 1 || amount > DataLimits.MaxResourceAmount)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Zásoba ložiska musí být 1 až " + DataLimits.MaxResourceAmount + ".");
            }

            Type = type ?? throw new ArgumentNullException(nameof(type));
            Origin = origin;
            Amount = amount;
        }

        /// <summary>Typ ložiska (surovina, velikost, výchozí zásoba) z <c>deposits.json</c>.</summary>
        public DepositTypeDef Type { get; }

        /// <summary>Levý horní roh ložiska (dlaždice s nejmenším X a Y).</summary>
        public TileCoord Origin { get; }

        /// <summary>Id suroviny z <c>resources.json</c>, např. <c>stone</c>.</summary>
        public string ResourceId => Type.ResourceId;

        /// <summary>
        /// Počáteční zásoba suroviny podle mapy (výchozí = zásoba typu), ještě
        /// PŘED vynásobením bohatostí surovin z nastavení zápasu.
        /// </summary>
        public int Amount { get; }

        /// <summary>
        /// Dvojnásobek souřadnic středu ložiska. Střed obdélníku 2 × 2 leží
        /// na hraně dlaždic (x + 1), u 3 × 3 uprostřed dlaždice (x + 1,5) –
        /// dvojnásobek je vždy celé číslo, takže se obejdeme bez zlomků.
        /// </summary>
        public TileCoord DoubledCenter => new TileCoord((2 * Origin.X) + Type.Width, (2 * Origin.Y) + Type.Height);
    }
}
