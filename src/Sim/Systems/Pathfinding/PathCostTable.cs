using System;
using Rts.Sim.Data;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Ceny pohybu po mřížce odvozené z tabulky pohybu (<c>data/movement.json</c>):
    /// cena průchodu dlaždicí pro každý způsob pohybu × typ terénu, cena hrany
    /// mezi dvěma sousedními dlaždicemi a heuristika pro A*.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Cena dlaždice</b> = 1 / násobitel rychlosti (CLAUDE.md, sekce 4), převedená
    /// na celé číslo: <c>FullSpeedTileCost · 100 / procenta</c>. Souš (100 %) = 100,
    /// mělká voda pro pozemní jednotku (50 %) = 200 – projít ji trvá dvakrát déle.
    /// Celočíselné dělení zaokrouhluje dolů (čísla jsou kladná); např. 33 % dá 303
    /// místo 303,03 – chyba pod 1 %, a hlavně všude stejná.
    /// </para>
    /// <para>
    /// <b>Cena hrany</b> z dlaždice A do sousední B = <c>(cena A + cena B) · délka</c>.
    /// Jednotka jde ze středu A do středu B: polovinu cesty po terénu A, polovinu
    /// po B – proto součet obou cen (konstantní ½ se vykrátí). Délka rovného kroku
    /// je <see cref="StraightFactor"/> = 70, šikmého <see cref="DiagonalFactor"/> = 99;
    /// 99 / 70 = 1,4143 ≈ √2 (chyba 0,01 %) a obojí jsou celá čísla.
    /// </para>
    /// <para>
    /// Proč průměr, a ne jen „cena dlaždice, na kterou vstupuji“: průměr je
    /// SYMETRICKÝ (A→B stojí stejně jako B→A). Flow field se počítá od cíle
    /// směrem k jednotkám; se symetrickými hranami vyjdou jeho ceny přesně
    /// stejně jako ceny A* od jednotky k cíli.
    /// </para>
    /// <para>
    /// Proč <c>long</c>, a ne <see cref="Core.Fix"/>: ceny se jen sčítají
    /// a porovnávají, zlomky nejsou potřeba. Nejdražší hrana je
    /// 2 · 10 000 · 99 ≈ 2 · 10⁶; i cesta přes milion dlaždic (bludiště na mapě
    /// 1024 × 1024) se do <c>long</c> vejde s obrovskou rezervou, do <c>int</c> ne.
    /// </para>
    /// </remarks>
    public sealed class PathCostTable
    {
        /// <summary>Cena průchodu dlaždicí při 100% rychlosti.</summary>
        public const int FullSpeedTileCost = 100;

        /// <summary>Cena „neprůchozí dlaždice“ (násobitel 0 %).</summary>
        public const int Impassable = 0;

        /// <summary>Délka rovného kroku (celé číslo, poměr k šikmému ≈ 1 : √2).</summary>
        public const int StraightFactor = 70;

        /// <summary>Délka šikmého kroku: 99 / 70 ≈ √2.</summary>
        public const int DiagonalFactor = 99;

        /// <summary>Procenta odpovídající plné rychlosti (100 %).</summary>
        private const int FullSpeedPercent = 100;

        /// <summary>Ceny po řádcích: <c>[pohyb · početTerénů + terén]</c>; 0 = neprůchozí.</summary>
        private readonly int[] tileCost;

        /// <summary>Pro každý způsob pohybu nejnižší cena dlaždice (pro heuristiku A*).</summary>
        private readonly int[] minTileCost;

        private readonly int terrainCount;

        /// <summary>Předpočítá ceny pro všechny způsoby pohybu a typy terénu.</summary>
        public PathCostTable(MovementRules rules)
        {
            if (rules == null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            terrainCount = rules.TerrainTypes.Count;
            int movementCount = rules.MovementTypes.Count;
            tileCost = new int[movementCount * terrainCount];
            minTileCost = new int[movementCount];

            for (int m = 0; m < movementCount; m++)
            {
                int min = int.MaxValue;
                for (int t = 0; t < terrainCount; t++)
                {
                    int percent = rules.GetSpeedPercent(m, t);
                    int cost = percent > MovementRules.ImpassablePercent
                        ? FullSpeedTileCost * FullSpeedPercent / percent
                        : Impassable;

                    // Pojistka: násobitel nad 10 000 % by dal cenu 0 = „neprůchozí“.
                    // Validace dat povoluje nejvýš 1 000 %, takže cena je vždy ≥ 10.
                    if (percent > MovementRules.ImpassablePercent && cost < 1)
                    {
                        cost = 1;
                    }

                    tileCost[m * terrainCount + t] = cost;
                    if (cost != Impassable && cost < min)
                    {
                        min = cost;
                    }
                }

                minTileCost[m] = min == int.MaxValue ? Impassable : min;
            }
        }

        /// <summary>Cena průchodu dlaždicí s terénem <paramref name="terrainIndex"/>; 0 = neprůchozí.</summary>
        public int GetTileCost(int movementIndex, int terrainIndex) => tileCost[movementIndex * terrainCount + terrainIndex];

        /// <summary>
        /// Cena hrany mezi dvěma sousedními dlaždicemi s cenami
        /// <paramref name="costA"/> a <paramref name="costB"/> (viz popis třídy).
        /// </summary>
        public static long EdgeCost(int costA, int costB, bool diagonal)
        {
            return (long)(costA + costB) * (diagonal ? DiagonalFactor : StraightFactor);
        }

        /// <summary>
        /// Heuristika A*: odhad ceny z dlaždice do cíle vzdáleného
        /// <paramref name="dx"/>, <paramref name="dy"/> dlaždic.
        /// </summary>
        /// <remarks>
        /// „Oktilová vzdálenost“ (octile distance): nejkratší cesta na mřížce
        /// s 8 směry bez překážek = min(|dx|,|dy|) šikmých kroků + zbytek rovných.
        /// Každý krok se ocení NEJLEVNĚJŠÍM terénem daného způsobu pohybu.
        /// Odhad proto nikdy nepřecení skutečnou cenu (heuristika je
        /// „přípustná“ a „konzistentní“) – A* pak najde opravdu nejlevnější cestu.
        /// Kdyby odhad přeceňoval, A* by byl rychlejší, ale mohl by třeba
        /// minout výhodný brod.
        /// </remarks>
        public long Heuristic(int movementIndex, int dx, int dy)
        {
            int ax = dx < 0 ? -dx : dx;
            int ay = dy < 0 ? -dy : dy;
            int diagonal = ax < ay ? ax : ay;
            int straight = (ax > ay ? ax : ay) - diagonal;
            long twoMin = 2L * minTileCost[movementIndex];
            return twoMin * ((long)diagonal * DiagonalFactor + (long)straight * StraightFactor);
        }
    }
}
