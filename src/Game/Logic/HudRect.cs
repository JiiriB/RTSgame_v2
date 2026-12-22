namespace Rts.Game.Logic
{
    /// <summary>
    /// Obdélník na obrazovce v pixelech (bez Godotu) – místo jedné části HUD
    /// (<see cref="HudLayout"/>) nebo mapy uvnitř minimapy (<see cref="MinimapMath"/>).
    /// </summary>
    public readonly struct HudRect
    {
        /// <summary>Vytvoří obdélník z levého horního rohu a velikosti.</summary>
        public HudRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        /// <summary>Levý okraj.</summary>
        public float X { get; }

        /// <summary>Horní okraj.</summary>
        public float Y { get; }

        /// <summary>Šířka.</summary>
        public float Width { get; }

        /// <summary>Výška.</summary>
        public float Height { get; }

        /// <summary>Pravý okraj.</summary>
        public float Right => X + Width;

        /// <summary>Spodní okraj.</summary>
        public float Bottom => Y + Height;

        /// <summary>Překrývají se obdélníky? (Pouhý dotyk hranou překryv není.)</summary>
        public bool Overlaps(HudRect other)
            => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

        /// <summary>Leží <paramref name="inner"/> celý uvnitř (včetně hrany)?</summary>
        public bool Contains(HudRect inner)
            => inner.X >= X && inner.Y >= Y && inner.Right <= Right && inner.Bottom <= Bottom;

        /// <summary>Zápis pro hlášky testů a kontroly HUD.</summary>
        public override string ToString() => "[" + X + ", " + Y + ", " + Width + " × " + Height + "]";
    }
}
