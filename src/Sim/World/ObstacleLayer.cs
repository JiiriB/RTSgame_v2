using System;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Dynamická vrstva překážek – SKUTEČNOST: které dlaždice zabírá objekt
    /// (ložisko, později budova) a který. Podle ní se řídí skutečné kolize.
    /// Hledání cesty ji NEČTE – plánuje podle znalosti týmu (<see cref="TeamKnowledge"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Odvozená data (CLAUDE.md, sekce 2): vrstva jde kdykoli sestavit znovu
    /// z ložisek ve <see cref="World"/>, proto není v hashi ani ve snapshotu.
    /// Po načtení hry ji svět postaví znovu.
    /// </para>
    /// <para>
    /// Pro každou dlaždici drží ID objektu (0 = volno). Objekty se nepřekrývají
    /// (hlídá to <see cref="World.CreateDeposit"/> a načtení mapy), takže jedno
    /// číslo na dlaždici stačí. ID se hodí i znalosti týmu – porovnává,
    /// JAKÝ objekt na dlaždici je, ne jen jestli nějaký.
    /// </para>
    /// <para>
    /// Objekty blokují pozemní, vodní i hybridní jednotky, ne letce
    /// (CLAUDE.md: budovy a ložiska neblokují <c>air</c>). To rozhoduje volající
    /// podle způsobu pohybu.
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy – pole má jednu položku na dlaždici
    /// (1024 × 1024 × 4 B = 4 MB). Dotaz i změna jsou O(1) na dlaždici.
    /// </para>
    /// </remarks>
    public sealed class ObstacleLayer
    {
        /// <summary>Hodnota „na dlaždici nic není“.</summary>
        public const int Empty = 0;

        private readonly int[] objectAt;
        private readonly int width;
        private readonly int height;

        /// <summary>Vytvoří prázdnou vrstvu pro mapu daných rozměrů.</summary>
        public ObstacleLayer(int width, int height)
        {
            this.width = width;
            this.height = height;
            objectAt = new int[width * height];
        }

        /// <summary>Je dlaždice (x, y) blokovaná objektem? Mimo mapu = ne (mapu hlídá terén).</summary>
        public bool IsBlocked(int x, int y)
        {
            return (uint)x < (uint)width && (uint)y < (uint)height && objectAt[(y * width) + x] != Empty;
        }

        /// <summary>Je dlaždice blokovaná objektem?</summary>
        public bool IsBlocked(TileCoord tile) => IsBlocked(tile.X, tile.Y);

        /// <summary>
        /// Pole „ID objektu na dlaždici“ po řádcích (index = y × šířka + x),
        /// ve tvaru, který čte <see cref="Systems.Movement.TerrainCollision"/>.
        /// Jen pro čtení – měnit ho smí jen tato třída.
        /// </summary>
        internal int[] Tiles => objectAt;

        /// <summary>ID objektu na dlaždici podle indexu po řádcích (0 = nic).</summary>
        internal int ObjectAt(int tileIndex) => objectAt[tileIndex];

        /// <summary>
        /// Je celý obdélník na mapě a volný?
        /// </summary>
        public bool IsFree(TileCoord origin, int rectWidth, int rectHeight)
        {
            if (origin.X < 0 || origin.Y < 0 || origin.X + rectWidth > width || origin.Y + rectHeight > height)
            {
                return false;
            }

            for (int y = origin.Y; y < origin.Y + rectHeight; y++)
            {
                for (int x = origin.X; x < origin.X + rectWidth; x++)
                {
                    if (objectAt[(y * width) + x] != Empty)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>Zapíše objekt <paramref name="objectId"/> na všechny dlaždice obdélníku.</summary>
        /// <exception cref="InvalidOperationException">Když je některá dlaždice obsazená (chyba v kódu – volající má ověřit <see cref="IsFree"/>).</exception>
        internal void Place(int objectId, TileCoord origin, int rectWidth, int rectHeight)
        {
            if (!IsFree(origin, rectWidth, rectHeight))
            {
                throw new InvalidOperationException("Objekt " + objectId + " se překrývá s jiným nebo přesahuje mapu.");
            }

            Fill(origin, rectWidth, rectHeight, objectId);
        }

        /// <summary>Uvolní dlaždice obdélníku (objekt zmizel).</summary>
        internal void Clear(TileCoord origin, int rectWidth, int rectHeight)
        {
            Fill(origin, rectWidth, rectHeight, Empty);
        }

        private void Fill(TileCoord origin, int rectWidth, int rectHeight, int value)
        {
            for (int y = origin.Y; y < origin.Y + rectHeight; y++)
            {
                for (int x = origin.X; x < origin.X + rectWidth; x++)
                {
                    objectAt[(y * width) + x] = value;
                }
            }
        }
    }
}
