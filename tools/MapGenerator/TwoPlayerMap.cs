using System;
using Rts.Sim.Data;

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
        /// <param name="data">Herní data (typy ložisek).</param>
        public static MapCanvas Build(GameData data)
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
            AddPair(canvas, data, "wealth", 52, 40);
            AddPair(canvas, data, "wealth", 28, 62);
            AddPair(canvas, data, "wood", 58, 56);
            AddPair(canvas, data, "wood", 24, 36);
            AddPair(canvas, data, "wood", 46, 68);
            AddPair(canvas, data, "stone", 62, 36);
            AddPair(canvas, data, "stone", 32, 26);
            AddPair(canvas, data, "steel", 20, 52);
            AddPair(canvas, data, "dragonglass", 50, 24);
            AddPair(canvas, data, "food", 36, 64);
            AddPair(canvas, data, "food", 60, 48);

            // Sporná ložiska u brodu.
            AddPair(canvas, data, "wealth", 100, 60);
            AddPair(canvas, data, "steel", 104, 72);

            // Ostrov: dračí sklo jen pro vodní / hybridní jednotky.
            AddPair(canvas, data, "dragonglass", Center - 4, Center - 4);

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

        /// <summary>
        /// Přidá naleziště a jeho kopii otočenou o 180° podle středu. Otočený
        /// obdélník w × h s rohem (x, y) má roh (Size − x − w, Size − y − h).
        /// </summary>
        private static void AddPair(MapCanvas canvas, GameData data, string resource, int x, int y)
        {
            foreach ((DepositTypeDef type, int px, int py) in ResourceSites.For(data, resource, x, y))
            {
                canvas.AddDeposit(type, px, py);
                canvas.AddDeposit(type, Size - px - type.Width, Size - py - type.Height);
            }
        }
    }
}
