using System;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Výšková mřížka mapy (úkol 6.5a): jedna hodnota na ROH dlaždice, tedy
    /// (šířka + 1) × (výška + 1) hodnot v centimetrech. Data JEN pro prezentaci.
    /// </summary>
    /// <remarks>
    /// Výška je v rozích, ne ve středech: sousední dlaždice sdílejí roh, takže povrch
    /// na sebe navazuje bez schodů. Centimetry jako celá čísla proto, že knihovna
    /// simulace nesmí používat <c>float</c> – na metry je převede až prezentace.
    /// </remarks>
    public sealed class MapHeightLayer
    {
        /// <summary>Počet centimetrů v metru (= na dlaždici).</summary>
        public const int CentimetresPerMetre = 100;

        private readonly short[] corners;

        /// <summary>Vytvoří vrstvu. Volá <see cref="MapHeightLoader"/>.</summary>
        internal MapHeightLayer(int width, int height, short[] corners)
        {
            Width = width;
            Height = height;
            this.corners = corners;
        }

        /// <summary>Šířka mapy v dlaždicích (rohů je o jeden víc).</summary>
        public int Width { get; }

        /// <summary>Výška mapy v dlaždicích (rohů je o jeden víc).</summary>
        public int Height { get; }

        /// <summary>Výška rohu [x, y] v cm; roh [x, y] je levý horní roh dlaždice [x, y].</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro roh mimo mapu.</exception>
        public int GetCorner(int x, int y)
        {
            if ((uint)x > (uint)Width || (uint)y > (uint)Height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), "Roh [" + x + ", " + y + "] je mimo mapu.");
            }

            return corners[(y * (Width + 1)) + x];
        }
    }
}
