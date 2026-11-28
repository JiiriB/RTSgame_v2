using System;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Grafická vrstva mapy: povrch (tráva, poušť…) každé dlaždice.
    /// Data JEN pro prezentaci (splatmap shader, minimapa). Simulace
    /// s touto třídou nikdy nepracuje – není ve stavu, v hashi ani v uložené hře.
    /// </summary>
    /// <remarks>
    /// Rozměry odpovídají herní vrstvě stejné mapy (obě čtou šířku a výšku
    /// ze sekce <c>[map]</c>). Další grafické údaje (dekorace, výška terénu)
    /// přibudou jako další sekce <c>[visual.*]</c>.
    /// </remarks>
    public sealed class MapSurfaceLayer
    {
        /// <summary>Povrch po řádcích: index do <see cref="SurfaceCatalog.Surfaces"/>.</summary>
        private readonly byte[] surfaces;

        /// <summary>Vytvoří vrstvu. Volá jen <see cref="MapSurfaceLoader"/>.</summary>
        internal MapSurfaceLayer(int width, int height, byte[] surfaces, SurfaceCatalog catalog)
        {
            Width = width;
            Height = height;
            this.surfaces = surfaces;
            Catalog = catalog;
        }

        /// <summary>Šířka v dlaždicích.</summary>
        public int Width { get; }

        /// <summary>Výška v dlaždicích.</summary>
        public int Height { get; }

        /// <summary>Katalog povrchů, do kterého ukazují indexy.</summary>
        public SurfaceCatalog Catalog { get; }

        /// <summary>Index povrchu na dlaždici (do <see cref="SurfaceCatalog.Surfaces"/>).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro dlaždici mimo mapu.</exception>
        public int GetSurface(int x, int y)
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), "Dlaždice [" + x + ", " + y + "] je mimo mapu.");
            }

            return surfaces[y * Width + x];
        }

        /// <summary>Povrch na dlaždici jako definice z dat.</summary>
        public SurfaceDef GetSurfaceDef(int x, int y) => Catalog.Surfaces[GetSurface(x, y)];
    }
}
