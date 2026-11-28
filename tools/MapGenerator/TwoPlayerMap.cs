using System;

namespace Rts.Tools.MapGenerator
{
    /// <summary>
    /// Testovací mapa 256 × 256 pro 2 hráče: „Brody“.
    /// </summary>
    /// <remarks>
    /// <para>Rozvržení (bodově symetrické podle středu):</para>
    /// <list type="bullet">
    /// <item>Hráč 0 vlevo nahoře, hráč 1 vpravo dole.</item>
    /// <item>Středem mapy shora dolů teče meandrující řeka: hluboké koryto
    /// lemované mělčinou. Pozemní jednotky ji překročí jen dvěma BRODY
    /// (mělká voda přes celou šířku, poloviční rychlost).</item>
    /// <item>Řeka se uprostřed rozlévá do jezera s OSTROVEM – ostrov
    /// s dračím sklem je dosažitelný jen vodními a hybridními jednotkami.</item>
    /// <item>Každý hráč má u základny ložiska všech 6 surovin, u brodů
    /// je bohatší sporné ložisko.</item>
    /// </list>
    /// </remarks>
    internal static class TwoPlayerMap
    {
        /// <summary>Strana mapy v dlaždicích.</summary>
        public const int Size = 256;

        private const int Center = Size / 2;

        private const int RiverDeepHalfWidth = 3;
        private const int RiverShallowHalfWidth = 5;
        private const int RiverAmplitude = 12;
        private const int RiverPeriod = 160;

        /// <summary>Řádky brodu (horní polovina; dolní vznikne zrcadlením).</summary>
        private const int FordFromY = 56;
        private const int FordToY = 64;

        private const int LakeDeepRadius = 22;
        private const int LakeShallowRadius = 26;
        private const int IslandRadius = 7;

        private const int StartX = 40;
        private const int StartY = 48;
        private const int StartClearRadius = 12;

        /// <summary>Vygeneruje mapu na plátno.</summary>
        public static MapCanvas Build()
        {
            var canvas = new MapCanvas(Size, Size);

            DrawRiver(canvas);

            // Skalní útvary (horní polovina; zrcadlením vzniknou i dole).
            canvas.Disc(78, 96, 6, MapCanvas.Blocked);
            canvas.Disc(96, 24, 5, MapCanvas.Blocked);
            canvas.Disc(20, 100, 7, MapCanvas.Blocked);
            canvas.Disc(170, 30, 8, MapCanvas.Blocked);
            canvas.Disc(200, 90, 5, MapCanvas.Blocked);
            for (int x = 60; x <= 92; x++)
            {
                // Hřbet chránící základnu z jihu, s průchodem uprostřed.
                if (x < 72 || x > 80)
                {
                    canvas.Set(x, 80, MapCanvas.Blocked);
                    canvas.Set(x, 81, MapCanvas.Blocked);
                }
            }

            // Vzhled: sníh u horního okraje vpravo, poušť kolem [210, 50].
            for (int y = 0; y < 14; y++)
            {
                for (int x = 140; x < Size; x++)
                {
                    canvas.SetSurface(x, y, MapCanvas.Snow);
                }
            }

            for (int y = 20; y < 80; y++)
            {
                for (int x = 180; x < 240; x++)
                {
                    int dx = x - 210;
                    int dy = y - 50;
                    if (dx * dx + dy * dy <= 28 * 28)
                    {
                        canvas.SetSurface(x, y, MapCanvas.Desert);
                    }
                }
            }

            canvas.Disc(StartX, StartY, StartClearRadius, MapCanvas.Land);
            canvas.MirrorTopHalfToBottom();

            // Jezero s ostrovem kreslíme až po zrcadlení – je samo souměrné
            // a přes středovou čáru by se zrcadlením rozbilo o jednu dlaždici.
            canvas.DiscAt(Center, Center, LakeShallowRadius, MapCanvas.Shallow);
            canvas.DiscAt(Center, Center, LakeDeepRadius, MapCanvas.Deep);
            canvas.DiscAt(Center, Center, IslandRadius, MapCanvas.Land);

            canvas.AddStart(0, StartX, StartY);
            canvas.AddStart(1, Size - 1 - StartX, Size - 1 - StartY);

            // Ložiska hráče 0 a jejich zrcadlové kopie pro hráče 1.
            AddPair(canvas, "wealth", 52, 40, 2500);
            AddPair(canvas, "wealth", 28, 62, 2500);
            AddPair(canvas, "wood", 58, 56, 1500);
            AddPair(canvas, "wood", 24, 36, 1500);
            AddPair(canvas, "wood", 46, 68, 1500);
            AddPair(canvas, "stone", 62, 36, 1500);
            AddPair(canvas, "stone", 32, 26, 1500);
            AddPair(canvas, "steel", 20, 52, 1200);
            AddPair(canvas, "dragonglass", 50, 24, 800);
            AddPair(canvas, "food", 36, 64, 1200);
            AddPair(canvas, "food", 60, 48, 1200);

            // Sporná ložiska u brodu.
            AddPair(canvas, "wealth", 100, 60, 4000);
            AddPair(canvas, "steel", 104, 72, 2000);

            // Ostrov: dračí sklo jen pro vodní / hybridní jednotky.
            AddPair(canvas, "dragonglass", Center - 3, Center - 3, 3000);

            return canvas;
        }

        /// <summary>
        /// Řeka: pro každý řádek střed koryta c(y) = 128 + A·sin(2π(y − 128)/P).
        /// Sinus je lichá funkce, takže c(256 − y) = 256 − c(y) – řeka je
        /// sama bodově souměrná a zrcadlení na ní nic nerozbije.
        /// </summary>
        private static void DrawRiver(MapCanvas canvas)
        {
            for (int y = 0; y < Size; y++)
            {
                double v = y + 0.5;
                double c = Center + RiverAmplitude * Math.Sin(2 * Math.PI * (v - Center) / RiverPeriod);
                bool ford = y >= FordFromY && y <= FordToY;
                for (int x = 0; x < Size; x++)
                {
                    double distance = Math.Abs(x + 0.5 - c);
                    if (distance <= RiverDeepHalfWidth && !ford)
                    {
                        canvas.Set(x, y, MapCanvas.Deep);
                    }
                    else if (distance <= RiverShallowHalfWidth || (ford && distance <= RiverShallowHalfWidth + 1))
                    {
                        canvas.Set(x, y, MapCanvas.Shallow);
                    }
                }
            }
        }

        /// <summary>Přidá ložisko a jeho kopii otočenou o 180° podle středu.</summary>
        private static void AddPair(MapCanvas canvas, string resource, int x, int y, int amount)
        {
            canvas.AddDeposit(resource, x, y, amount);
            canvas.AddDeposit(resource, Size - 1 - x, Size - 1 - y, amount);
        }
    }
}
