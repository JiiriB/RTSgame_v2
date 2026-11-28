using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Mapa viděná jako vážený graf pro JEDEN způsob pohybu: uzly = průchozí
    /// dlaždice, hrany = povolené kroky do 8 sousedů s cenou z <see cref="PathCostTable"/>.
    /// Sdílí ho A* i flow field, takže oba pracují s naprosto stejným grafem.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Graf se nikam neukládá – hrany se počítají „za běhu“ z terénu mapy
    /// (implicitní graf). Uložit 8 hran pro každou z milionu dlaždic by
    /// stálo desítky MB a nic by nezrychlilo.
    /// </para>
    /// <para>
    /// Pravidlo rohů („no corner cutting“): šikmý krok je povolený, jen když
    /// jsou průchozí OBĚ dlaždice, přes jejichž roh vede. Jinak by jednotka
    /// proklouzla mezi dvěma skalami, které se dotýkají rohem (a oblasti
    /// dosažitelnosti počítané přes 4 sousedy by přestaly platit).
    /// Pravidlo je symetrické – krok A→B je povolený právě když B→A.
    /// </para>
    /// </remarks>
    internal readonly struct MovementGrid
    {
        private readonly byte[] terrain;
        private readonly PathCostTable costs;

        /// <summary>Vytvoří pohled na mapu pro způsob pohybu <paramref name="movementIndex"/>.</summary>
        public MovementGrid(Map map, PathCostTable costs, int movementIndex)
        {
            terrain = map.TerrainArray;
            this.costs = costs;
            MovementIndex = movementIndex;
            Width = map.Width;
            Height = map.Height;
        }

        /// <summary>Způsob pohybu.</summary>
        public int MovementIndex { get; }

        /// <summary>Šířka mapy.</summary>
        public int Width { get; }

        /// <summary>Výška mapy.</summary>
        public int Height { get; }

        /// <summary>Cena dlaždice s indexem <paramref name="tile"/> (0 = neprůchozí).</summary>
        public int TileCost(int tile) => costs.GetTileCost(MovementIndex, terrain[tile]);

        /// <summary>Index dlaždice po řádcích.</summary>
        public int IndexOf(TileCoord tile) => tile.Y * Width + tile.X;

        /// <summary>Souřadnice dlaždice z indexu.</summary>
        public TileCoord CoordOf(int tile) => new TileCoord(tile % Width, tile / Width);

        /// <summary>
        /// Zkusí krok z dlaždice <paramref name="tile"/> směrem <paramref name="direction"/>.
        /// </summary>
        /// <param name="tile">Index výchozí dlaždice (musí být průchozí).</param>
        /// <param name="direction">Směr z <see cref="GridDirections"/>.</param>
        /// <param name="neighbour">Index cílové dlaždice.</param>
        /// <param name="edgeCost">Cena kroku.</param>
        /// <returns>True, pokud je krok povolený (soused je na mapě, průchozí a neřeže roh).</returns>
        public bool TryStep(int tile, int direction, out int neighbour, out long edgeCost)
        {
            int x = tile % Width;
            int y = tile / Width;
            int dx = GridDirections.Dx(direction);
            int dy = GridDirections.Dy(direction);
            int nx = x + dx;
            int ny = y + dy;
            neighbour = -1;
            edgeCost = 0;

            if ((uint)nx >= (uint)Width || (uint)ny >= (uint)Height)
            {
                return false;
            }

            int candidate = ny * Width + nx;
            int neighbourCost = TileCost(candidate);
            if (neighbourCost == PathCostTable.Impassable)
            {
                return false;
            }

            bool diagonal = GridDirections.IsDiagonal(direction);
            if (diagonal
                && (TileCost(y * Width + nx) == PathCostTable.Impassable
                    || TileCost(ny * Width + x) == PathCostTable.Impassable))
            {
                return false;
            }

            neighbour = candidate;
            edgeCost = PathCostTable.EdgeCost(TileCost(tile), neighbourCost, diagonal);
            return true;
        }
    }
}
