namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Osm směrů pohybu po mřížce v PEVNÉM pořadí: nejdřív 4 rovné
    /// (východ, západ, jih, sever), pak 4 šikmé (JV, JZ, SV, SZ).
    /// </summary>
    /// <remarks>
    /// <para>
    /// DETERMINISMUS: hledání cesty prochází sousedy vždy v tomto pořadí.
    /// Na otevřené souši existuje mnoho stejně drahých cest; která z nich
    /// vyhraje, závisí na pořadí zkoumání. Pevné pořadí = stejná cesta všude.
    /// </para>
    /// <para>
    /// Rovné směry jsou první záměrně: při shodě ceny (u flow fieldu) dostane
    /// přednost rovný krok, což dává přirozenější pohyb.
    /// </para>
    /// <para>
    /// Osa Y roste „dolů“ (viz <see cref="GameWorld.TileCoord"/>), proto je
    /// jih = +Y a sever = −Y.
    /// </para>
    /// </remarks>
    public static class GridDirections
    {
        /// <summary>Počet směrů.</summary>
        public const int Count = 8;

        /// <summary>Hodnota „žádný směr“ (cíl flow fieldu nebo nedosažitelná dlaždice).</summary>
        public const byte None = byte.MaxValue;

        /// <summary>Index prvního šikmého směru; směry 0–3 jsou rovné, 4–7 šikmé.</summary>
        public const int FirstDiagonal = 4;

        /// <summary>Posun na ose X pro každý směr.</summary>
        private static readonly int[] DxTable = { 1, -1, 0, 0, 1, -1, 1, -1 };

        /// <summary>Posun na ose Y pro každý směr.</summary>
        private static readonly int[] DyTable = { 0, 0, 1, -1, 1, 1, -1, -1 };

        /// <summary>Posun na ose X pro směr <paramref name="direction"/> (−1, 0, 1).</summary>
        public static int Dx(int direction) => DxTable[direction];

        /// <summary>Posun na ose Y pro směr <paramref name="direction"/> (−1, 0, 1).</summary>
        public static int Dy(int direction) => DyTable[direction];

        /// <summary>True pro šikmý směr.</summary>
        public static bool IsDiagonal(int direction) => direction >= FirstDiagonal;
    }
}
