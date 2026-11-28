using System;
using Rts.Sim.Core;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Prostorová mřížka (spatial grid / uniform grid): mapa rozdělená
    /// na čtvercové buňky, v každé seznam jednotek, které v ní stojí.
    /// Odpovídá na otázku „kdo je blízko bodu P?“ bez procházení všech jednotek.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč:</b> kolize „každý s každým“ je pro 1 600 jednotek
    /// 1 600² / 2 ≈ 1,3 milionu dvojic každý krok. S mřížkou se každá jednotka
    /// dívá jen do pár buněk kolem sebe, takže práce roste lineárně s počtem jednotek.
    /// Alternativy: quadtree (lepší pro velmi nerovnoměrně rozložené objekty, ale
    /// složitější a pomalejší na stavbu) nebo seřazení podle os (sweep and prune).
    /// Pro jednotky podobné velikosti je rovnoměrná mřížka nejjednodušší a nejrychlejší.
    /// </para>
    /// <para>
    /// <b>Stavba řazením počítáním (counting sort)</b>, každý krok znovu:
    /// 1) spočítat, kolik jednotek padne do každé buňky, 2) průběžné součty
    /// → kde v poli <c>items</c> začíná každá buňka, 3) rozepsat jednotky.
    /// Žádné seznamy ani slovníky, žádná alokace za běhu.
    /// DETERMINISMUS: jednotky se rozepisují v pořadí indexu (= pořadí EntityId),
    /// takže uvnitř buňky jsou vždy seřazené vzestupně.
    /// </para>
    /// <para>
    /// Mřížka je ODVOZENÁ data: kdykoli jde postavit znovu z pozic, proto
    /// není v hashi ani ve snapshotu (CLAUDE.md, sekce 2).
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy – pole buněk má (šířka/2) × (výška/2)
    /// prvků a každá stavba ho celé vynuluje: mapa 1024 × 1024 → 262 144 buněk,
    /// ~1 MB paměti, vynulování ~0,1 ms. Zbytek stavby je úměrný počtu jednotek.
    /// </para>
    /// </remarks>
    internal sealed class SpatialGrid
    {
        /// <summary>
        /// Strana buňky v dlaždicích. Dvě dlaždice ≈ dva průměry typické jednotky
        /// (poloměr 0,4–0,5): dotaz obvykle projde 3 × 3 buňky s pár jednotkami.
        /// Menší buňky = víc prázdných buněk k procházení, větší = víc
        /// zbytečně kontrolovaných dvojic.
        /// </summary>
        public const int CellSizeTiles = 2;

        /// <summary>Strana buňky v surových jednotkách <see cref="Fix"/>.</summary>
        private const long CellSizeRaw = CellSizeTiles * Fix.Scale;

        /// <summary>
        /// Začátek každé buňky v <see cref="items"/>; buňka c zabírá
        /// <c>items[cellStart[c] .. cellStart[c + 1])</c>. Délka = počet buněk + 1.
        /// </summary>
        private readonly int[] cellStart;

        /// <summary>Pomocné pole pro rozepisování (kam zapsat další jednotku buňky).</summary>
        private readonly int[] cursor;

        /// <summary>Indexy jednotek seřazené podle buněk.</summary>
        private int[] items = Array.Empty<int>();

        /// <summary>Buňka každé jednotky (podle indexu jednotky).</summary>
        private int[] cellOfItem = Array.Empty<int>();

        /// <summary>Vytvoří mřížku pro mapu daných rozměrů (v dlaždicích).</summary>
        public SpatialGrid(int mapWidth, int mapHeight)
        {
            // Zaokrouhlení nahoru: liché rozměry mapy mají poslední buňku poloviční.
            Columns = (mapWidth + CellSizeTiles - 1) / CellSizeTiles;
            Rows = (mapHeight + CellSizeTiles - 1) / CellSizeTiles;
            cellStart = new int[Columns * Rows + 1];
            cursor = new int[Columns * Rows];
        }

        /// <summary>Počet sloupců buněk.</summary>
        public int Columns { get; }

        /// <summary>Počet řádků buněk.</summary>
        public int Rows { get; }

        /// <summary>
        /// Postaví mřížku z pozic <c>positions[0 .. count)</c>. Index pozice
        /// = index jednotky v <see cref="GameWorld.World.Entities"/>.
        /// </summary>
        public void Build(FixVec2[] positions, int count)
        {
            if (items.Length < count)
            {
                items = new int[count];
                cellOfItem = new int[count];
            }

            Array.Clear(cellStart);

            // 1) Počty v buňkách (posunuté o 1 – připravuje průběžné součty).
            for (int i = 0; i < count; i++)
            {
                int cell = CellIndex(positions[i]);
                cellOfItem[i] = cell;
                cellStart[cell + 1]++;
            }

            // 2) Průběžné součty: cellStart[c] = počet jednotek ve všech buňkách před c.
            for (int c = 0; c < cursor.Length; c++)
            {
                cellStart[c + 1] += cellStart[c];
            }

            // 3) Rozepsání. DETERMINISMUS: vzestupně podle indexu jednotky.
            Array.Copy(cellStart, cursor, cursor.Length);
            for (int i = 0; i < count; i++)
            {
                items[cursor[cellOfItem[i]]++] = i;
            }
        }

        /// <summary>
        /// Rozsah buněk, které pokrývají čtverec se středem <paramref name="center"/>
        /// a poloviční stranou <paramref name="reach"/> (oříznutý na mapu).
        /// Každá jednotka do vzdálenosti <paramref name="reach"/> leží v některé z nich.
        /// </summary>
        public void GetCellRange(FixVec2 center, Fix reach, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = CellCoord(center.X.Raw - reach.Raw, Columns);
            maxX = CellCoord(center.X.Raw + reach.Raw, Columns);
            minY = CellCoord(center.Y.Raw - reach.Raw, Rows);
            maxY = CellCoord(center.Y.Raw + reach.Raw, Rows);
        }

        /// <summary>Indexy jednotek v buňce (cx, cy), vzestupně.</summary>
        public ReadOnlySpan<int> GetCell(int cx, int cy)
        {
            int cell = cy * Columns + cx;
            return new ReadOnlySpan<int>(items, cellStart[cell], cellStart[cell + 1] - cellStart[cell]);
        }

        private int CellIndex(FixVec2 position)
        {
            return CellCoord(position.Y.Raw, Rows) * Columns + CellCoord(position.X.Raw, Columns);
        }

        /// <summary>
        /// Souřadnice buňky pro surovou souřadnici, oříznutá na 0 .. limit−1.
        /// Pozice jednotek jsou vždy na mapě (nezáporné), takže celočíselné dělení
        /// (zaokrouhlení k nule) je tu totéž co zaokrouhlení dolů; pro záporné
        /// hodnoty z dotazů u okraje mapy zafunguje oříznutí na 0.
        /// </summary>
        private static int CellCoord(long raw, int limit)
        {
            if (raw <= 0)
            {
                return 0;
            }

            long cell = raw / CellSizeRaw;
            return cell >= limit ? limit - 1 : (int)cell;
        }
    }
}
