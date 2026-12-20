using System;
using System.Globalization;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Barva RGB v rozsahu 0–1 bez závislosti na Godotu (převod na <c>Godot.Color</c>
    /// je jeden řádek v kódu zobrazení).
    /// </summary>
    public readonly struct RgbColor
    {
        /// <summary>Délka zápisu „#RRGGBB“.</summary>
        private const int HexLength = 7;

        /// <summary>Nejvyšší hodnota jednoho kanálu v zápisu „#RRGGBB“.</summary>
        private const float ByteMax = 255f;

        /// <summary>Vytvoří barvu z kanálů 0–1.</summary>
        public RgbColor(float r, float g, float b)
        {
            R = r;
            G = g;
            B = b;
        }

        /// <summary>Červená 0–1.</summary>
        public float R { get; }

        /// <summary>Zelená 0–1.</summary>
        public float G { get; }

        /// <summary>Modrá 0–1.</summary>
        public float B { get; }

        /// <summary>
        /// Přečte barvu „#RRGGBB“ z dat (<c>visual.color</c>, <c>surfaces.json</c>).
        /// Neplatný nebo prázdný zápis vrátí <paramref name="fallback"/> –
        /// data už validoval loader, prázdná barva znamená „nezadáno“.
        /// </summary>
        public static RgbColor FromHex(string? hex, RgbColor fallback)
        {
            if (hex == null || hex.Length != HexLength || hex[0] != '#'
                || !int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
            {
                return fallback;
            }

            return new RgbColor(
                ((value >> 16) & 0xFF) / ByteMax,
                ((value >> 8) & 0xFF) / ByteMax,
                (value & 0xFF) / ByteMax);
        }

        /// <summary>Barva ztmavená / zesvětlená násobkem (1 = beze změny), oříznutá na 0–1.</summary>
        public RgbColor Scale(float factor) => new RgbColor(
            Math.Clamp(R * factor, 0f, 1f),
            Math.Clamp(G * factor, 0f, 1f),
            Math.Clamp(B * factor, 0f, 1f));
    }
}
