using System;
using System.Collections.Generic;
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
    /// <item>Každý hráč má u základny stejnou STARTOVNÍ SADU
    /// (<see cref="ResourceSites"/>). Expanze: velký zlatý důl za hřbetem,
    /// malé doly a lomy, perly v mělčinách řeky, ryby na okraji jezera
    /// a v řece, krystaly dračího skla na ose mezi starty (stejně daleko
    /// od obou) a na ostrově.</item>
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

        /// <summary>
        /// Vnější poloměr mělčiny jezera. Mělký prstenec přetíná koryto řeky
        /// a tvoří tak další pozemní přechod – v místě koryta jen 2 dlaždice
        /// široký a lomený („esíčko“). Tam dav dřív uvázl; úkol 4.1 proto
        /// poloměr dočasně zvětšil na 28 (přechod ≥ 3). Úkol 5.0 chybu pohybu
        /// opravil (přednost ve skupině + míření v ohybu), takže mapa má zase
        /// původní poloměr 26 – lomený průchod šířky 2 je platný podle pravidla C
        /// a pohyb ho musí zvládnout (test MovementTests, výřez v SBendTests).
        /// </summary>
        private const int LakeShallowRadius = 26;
        private const int IslandRadius = 7;

        private const int StartX = 40;
        private const int StartY = 48;
        private const int StartClearRadius = 12;

        /// <summary>Kopce horní poloviny: střed, poloměr (dlaždice) a výška (m); dolní vzniknou zrcadlením.</summary>
        private static readonly (int X, int Y, int Radius, double Height)[] Hills =
        {
            (68, 34, 15, 2.5),
            (90, 48, 17, 3),
            (22, 78, 16, 2.5),
            (84, 118, 20, 3.5),
            (208, 50, 24, 4),
            (178, 92, 18, 3),
        };

        /// <summary>Jak daleko od zadaného bodu se hledá vhodná vodní dlaždice pro perly a ryby.</summary>
        private const int SearchRadius = 12;

        /// <summary>Vygeneruje mapu na plátno.</summary>
        /// <param name="data">Herní data (typy ložisek).</param>
        public static MapCanvas Build(GameData data)
        {
            var canvas = new MapCanvas(Size, Size, data.Movement);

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

            // Startovní sada hráče 0 (směr „ven“ = od středu mapy ke startu)
            // a její zrcadlová kopie pro hráče 1.
            double outAngle = Math.Atan2(StartY + 0.5 - Center, StartX + 0.5 - Center);
            AddPair(canvas, ResourceSites.ForStart(data, StartX, StartY, outAngle));

            // Expanze hráče 0 (a zrcadlově hráče 1) – všechny dál než 30 dlaždic
            // od obou startů, takže férovost startů neovlivní.
            AddPair(canvas, Single(data, "gold_mine_large", 60, 150));
            AddPair(canvas, ResourceSites.GroveAt(data, 66, 142));
            AddPair(canvas, Single(data, "gold_mine_small", 100, 60));
            AddPair(canvas, Single(data, "gold_mine_small", 102, 63));
            AddPair(canvas, Single(data, "iron_mine_small", 104, 72));
            AddPair(canvas, Single(data, "stone_quarry_small", 70, 112));
            AddPair(canvas, Single(data, "stone_quarry_small", 73, 113));

            // Perly: v mělčině řeky (jen mělká voda – stavitel k nim dojde brodem).
            AddNearest(canvas, data, "pearls", 128, 24, (x, y) => canvas.Get(x, y) == MapCanvas.Shallow);
            AddNearest(canvas, data, "pearls", 128, 36, (x, y) => canvas.Get(x, y) == MapCanvas.Shallow);

            // Ryby: hluboká voda na OKRAJI (soused mělčina), aby je stavitel
            // vylovil ze sousední dlaždice; jedny ryby v mělčině řeky.
            AddNearest(canvas, data, "fish", Center - LakeDeepRadius, Center - 6, IsReachableDeepWater(canvas));
            AddNearest(canvas, data, "fish", Center - 6, Center - LakeDeepRadius, IsReachableDeepWater(canvas));
            AddNearest(canvas, data, "fish", 128, 100, IsReachableDeepWater(canvas));
            AddNearest(canvas, data, "fish", 120, 90, (x, y) => canvas.Get(x, y) == MapCanvas.Shallow);

            // Krystaly na klíčových místech: na ose mezi starty, tj. stejně daleko
            // od obou (bod osy se zrcadlením zobrazí opět na osu).
            AddPair(canvas, Single(data, "dragonglass_crystal", 182, 65));
            AddPair(canvas, Single(data, "dragonglass_crystal", 184, 67));
            AddPair(canvas, Single(data, "dragonglass_crystal", 180, 67));

            // Ostrov: dračí sklo jen pro vodní / hybridní jednotky.
            AddPair(canvas, Single(data, "dragonglass_crystal", Center - 2, Center - 2));
            AddPair(canvas, Single(data, "dragonglass_crystal", Center - 2, Center + 1));

            // Mírné kopce (jen vzhled): mimo základny, ale dost blízko, aby byly hned vidět.
            foreach ((int x, int y, int radius, double height) in Hills)
            {
                canvas.AddHill(x, y, radius, height);
                canvas.AddHill(Size - x, Size - y, radius, height);
            }

            return canvas;
        }

        /// <summary>
        /// Hluboká voda, která sousedí s mělčinou – stavitel ryby vyloví
        /// z mělčiny vedle (CLAUDE.md, „Perly a ryby“). Souš jako soused se
        /// tu nepočítá, protože souš u hluboké vody je na této mapě jen ostrov.
        /// </summary>
        private static Func<int, int, bool> IsReachableDeepWater(MapCanvas canvas)
        {
            return (x, y) => canvas.Get(x, y) == MapCanvas.Deep && canvas.HasNeighbour(x, y, MapCanvas.Shallow, MapCanvas.Shallow);
        }

        /// <summary>Jedno ložisko typu <paramref name="typeId"/> s levým horním rohem (x, y).</summary>
        private static List<(DepositTypeDef Type, int X, int Y)> Single(GameData data, string typeId, int x, int y)
        {
            return new List<(DepositTypeDef Type, int X, int Y)> { (data.GetDepositType(typeId), x, y) };
        }

        /// <summary>
        /// Přidá ložisko 1×1 na volnou dlaždici nejblíž (x, y), která splňuje
        /// podmínku, a jeho zrcadlovou kopii (terén je souměrný, takže ji splní také).
        /// </summary>
        private static void AddNearest(MapCanvas canvas, GameData data, string typeId, int x, int y, Func<int, int, bool> predicate)
        {
            (int px, int py) = canvas.FindNearest(x, y, SearchRadius, (tx, ty) => predicate(tx, ty) && canvas.IsFree(tx, ty)
                && canvas.IsFree(Size - 1 - tx, Size - 1 - ty) && (tx, ty) != (Size - 1 - tx, Size - 1 - ty));
            AddPair(canvas, Single(data, typeId, px, py));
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
        /// Přidá ložiska a jejich kopie otočené o 180° podle středu. Otočený
        /// obdélník w × h s rohem (x, y) má roh (Size − x − w, Size − y − h).
        /// </summary>
        private static void AddPair(MapCanvas canvas, List<(DepositTypeDef Type, int X, int Y)> pieces)
        {
            foreach ((DepositTypeDef type, int px, int py) in pieces)
            {
                canvas.AddDeposit(type, px, py);
                canvas.AddDeposit(type, Size - px - type.Width, Size - py - type.Height);
            }
        }
    }
}
