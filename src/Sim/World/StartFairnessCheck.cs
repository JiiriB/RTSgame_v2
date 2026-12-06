using System;
using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Kontrola férovosti startů (CLAUDE.md, „Mapa a férovost“): sečte zásobu
    /// každé suroviny v ložiscích v okruhu kolem každého startu a ohlásí
    /// VAROVÁNÍ, když se starty liší víc, než dovoluje
    /// <see cref="StartFairnessRule.TolerancePercent"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč po surovinách a ne jeden celkový součet:</b> start bez zlatého
    /// dolu, ale s pěti stromy navíc by měl podobný celkový součet, a přesto by
    /// byl zjevně nefér. Každá surovina se proto porovnává zvlášť.
    /// </para>
    /// <para>
    /// <b>Okruh:</b> ložisko patří ke startu, když jeho STŘED leží v kruhu
    /// o poloměru <see cref="StartFairnessRule.RadiusTiles"/> kolem středu
    /// startovní dlaždice. Počítá se s dvojnásobnými souřadnicemi (střed
    /// ložiska 2 × 2 leží na hraně dlaždice) – vše zůstává v celých číslech.
    /// </para>
    /// <para>
    /// <b>Varování, ne chyba:</b> asymetrické mapy mohou být záměrné
    /// (scénáře, mise); autor jen musí o rozdílu vědět.
    /// </para>
    /// <para>
    /// Běží jednou při načtení mapy (ne v simulaci); cena = starty × ložiska.
    /// </para>
    /// </remarks>
    public static class StartFairnessCheck
    {
        /// <summary>
        /// Najde nerovnosti mezi starty. Mapa s jedním startem nemá s čím
        /// srovnávat – vrátí prázdný seznam.
        /// </summary>
        /// <returns>Varování v pořadí surovin podle id (ordinal) – vždy stejně.</returns>
        public static IReadOnlyList<MapWarning> Find(Map map, StartFairnessRule rule)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            if (rule == null)
            {
                throw new ArgumentNullException(nameof(rule));
            }

            var warnings = new List<MapWarning>();
            if (map.PlayerCount < 2)
            {
                return warnings;
            }

            foreach (string resourceId in ResourceIds(map))
            {
                long[] totals = TotalsAroundStarts(map, rule, resourceId);
                int richest = 0;
                int poorest = 0;
                for (int player = 1; player < totals.Length; player++)
                {
                    // Při shodě vyhrává nižší číslo hráče – stabilní text hlášky.
                    richest = totals[player] > totals[richest] ? player : richest;
                    poorest = totals[player] < totals[poorest] ? player : poorest;
                }

                // Celočíselně: rozdíl · 100 > tolerance · maximum ⇔ rozdíl > tolerance % maxima.
                long difference = totals[richest] - totals[poorest];
                if (difference * 100 > (long)rule.TolerancePercent * totals[richest])
                {
                    TileCoord at = map.StartPositions[poorest];
                    warnings.Add(new MapWarning(
                        at,
                        "Nerovné starty – surovina \"" + resourceId + "\" v okruhu " + rule.RadiusTiles + " dlaždic: hráč "
                        + richest + " má " + totals[richest] + ", hráč " + poorest + " jen " + totals[poorest]
                        + " (start " + at + "; povolený rozdíl " + rule.TolerancePercent + " %)."));
                }
            }

            return warnings;
        }

        /// <summary>
        /// Součet zásob suroviny <paramref name="resourceId"/> v okruhu kolem
        /// každého startu (index = číslo hráče). Zásoba je ta z mapy – bohatost
        /// surovin násobí všechna ložiska stejně, na férovosti nic nemění.
        /// </summary>
        public static long[] TotalsAroundStarts(Map map, StartFairnessRule rule, string resourceId)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            if (rule == null)
            {
                throw new ArgumentNullException(nameof(rule));
            }

            var totals = new long[map.PlayerCount];
            long doubledRadius = 2L * rule.RadiusTiles;
            for (int player = 0; player < totals.Length; player++)
            {
                TileCoord start = map.StartPositions[player];

                // Dvojnásobný střed startovní dlaždice: 2x + 1.
                long startX2 = (2L * start.X) + 1;
                long startY2 = (2L * start.Y) + 1;
                foreach (MapDeposit deposit in map.Deposits)
                {
                    if (!string.Equals(deposit.ResourceId, resourceId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    TileCoord center = deposit.DoubledCenter;
                    long dx = center.X - startX2;
                    long dy = center.Y - startY2;
                    if ((dx * dx) + (dy * dy) <= doubledRadius * doubledRadius)
                    {
                        totals[player] += deposit.Amount;
                    }
                }
            }

            return totals;
        }

        /// <summary>
        /// Id surovin, které se na mapě vyskytují, seřazená ordinal.
        /// DETERMINISMUS (a stabilní výpis): pořadí nezávisí na pořadí ložisek v souboru.
        /// </summary>
        private static List<string> ResourceIds(Map map)
        {
            var ids = new List<string>();
            foreach (MapDeposit deposit in map.Deposits)
            {
                if (!ids.Contains(deposit.ResourceId))
                {
                    ids.Add(deposit.ResourceId);
                }
            }

            ids.Sort(string.CompareOrdinal);
            return ids;
        }
    }
}
