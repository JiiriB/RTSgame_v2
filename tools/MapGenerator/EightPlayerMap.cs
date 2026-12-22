using System;
using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Tools.MapGenerator
{
    /// <summary>
    /// Testovací mapa 512 × 512 pro 8 hráčů (4v4): „Kruh“.
    /// </summary>
    /// <remarks>
    /// <para>Rozvržení (souměrné po 45°):</para>
    /// <list type="bullet">
    /// <item>8 startů na kružnici o poloměru 200 kolem středu.</item>
    /// <item>Mezi sousedy skalní hřbety od středu k okraji, každý s průchodem.</item>
    /// <item>Kolem středu prstenec mělké vody („příkop“) – pozemní jednotky
    /// ho přebrodí poloviční rychlostí, lodě v něm tvoří samostatnou oblast.</item>
    /// <item>Uprostřed hluboké jezero s ostrovem (dračí sklo jen pro vodní
    /// a hybridní jednotky).</item>
    /// <item>Každý hráč má u základny stejnou STARTOVNÍ SADU
    /// (<see cref="ResourceSites"/>), otočenou podle směru startu.</item>
    /// <item>Mezi příkopem a jezerem leží 8 sporných klíčových míst (velký
    /// zlatý důl + krystaly), každé stejně daleko od dvou sousedních startů;
    /// krystaly na ostrově jsou stejně daleko od všech.</item>
    /// <item>Expanze: malé doly a lomy, perly v příkopu, ryby na okraji
    /// jezera a v rybnících.</item>
    /// </list>
    /// </remarks>
    internal static class EightPlayerMap
    {
        /// <summary>Strana mapy v dlaždicích.</summary>
        public const int Size = 512;

        /// <summary>Počet hráčů.</summary>
        public const int Players = 8;

        private const double Center = Size / 2.0;
        private const double StartRadius = 200;
        private const int StartClearRadius = 12;

        private const double LakeDeepRadius = 60;
        private const double LakeShallowRadius = 66;
        private const double IslandRadius = 14;
        private const double MoatInnerRadius = 120;
        private const double MoatOuterRadius = 125;

        private const double RidgeFrom = 140;
        private const double RidgeTo = 250;
        private const double RidgeHalfWidth = 3;
        private const double RidgeGapFrom = 185;
        private const double RidgeGapTo = 205;

        private const double ContestedRadius = 95;

        /// <summary>Poloměr kružnice, na které leží rybníky u základen.</summary>
        private const double PondRadius = 232;

        /// <summary>Úhlový posun rybníka od směru startu (radiány).</summary>
        private const double PondAngleOffset = 0.21;

        /// <summary>Poloměr rybníka v dlaždicích.</summary>
        private const int PondSize = 5;

        /// <summary>Kde leží malé doly a lomy expanze: poloměr a úhlový posun od směru startu.</summary>
        private const double ExpansionRadius = 150;

        private const double ExpansionAngleOffset = -0.25;

        /// <summary>Střed příkopu (perly).</summary>
        private const double MoatMiddleRadius = (MoatInnerRadius + MoatOuterRadius) / 2;

        /// <summary>Jak daleko od zadaného bodu se hledá vhodná dlaždice pro perly a ryby.</summary>
        private const int SearchRadius = 8;

        /// <summary>
        /// Malá ložiska expanze: (typ, posun ven, posun do boku) od středu expanze
        /// v místní soustavě hráče.
        /// </summary>
        private static readonly (string Type, int Out, int Side)[] ExpansionDeposits =
        {
            ("gold_mine_small", 0, 0),
            ("gold_mine_small", 0, 3),
            ("stone_quarry_small", 3, -3),
            ("stone_quarry_small", 6, -3),
            ("iron_mine_small", -3, -3),
        };

        /// <summary>Kopce každého hráče: úhel od směru startu (rad), poloměr, velikost (dlaždice) a výška (m).</summary>
        private static readonly (double Angle, double Radius, double Size, double Height)[] Hills =
        {
            (0.13, 178, 15, 2.5),
            (-0.18, 172, 18, 3.5),
            (0.02, 152, 16, 3),
        };

        /// <summary>Vygeneruje mapu na plátno.</summary>
        /// <param name="data">Herní data (typy ložisek).</param>
        public static MapCanvas Build(GameData data)
        {
            var canvas = new MapCanvas(Size, Size, data.Movement);

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    double dx = x + 0.5 - Center;
                    double dy = y + 0.5 - Center;
                    double r = Math.Sqrt(dx * dx + dy * dy);

                    if (r >= MoatInnerRadius && r <= MoatOuterRadius)
                    {
                        canvas.Set(x, y, MapCanvas.Shallow);
                    }
                    else if (r >= RidgeFrom && r <= RidgeTo && (r < RidgeGapFrom || r > RidgeGapTo) && IsOnRidge(dx, dy))
                    {
                        canvas.Set(x, y, MapCanvas.Blocked);
                    }

                    // Vzhled: sníh na severu, poušť na jihu (jen grafická vrstva).
                    if (r > 150 && dy < -0.7 * r)
                    {
                        canvas.SetSurface(x, y, MapCanvas.Snow);
                    }
                    else if (r > 150 && dy > 0.7 * r)
                    {
                        canvas.SetSurface(x, y, MapCanvas.Desert);
                    }
                }
            }

            canvas.DiscAt(Center, Center, LakeShallowRadius, MapCanvas.Shallow);
            canvas.DiscAt(Center, Center, LakeDeepRadius, MapCanvas.Deep);
            canvas.DiscAt(Center, Center, IslandRadius, MapCanvas.Land);

            for (int player = 0; player < Players; player++)
            {
                double angle = player * 2 * Math.PI / Players;

                // Rybník kousek stranou od každé základny (ryby, rozmanitost terénu).
                double pondAngle = angle + PondAngleOffset;
                canvas.DiscAt(Center + PondRadius * Math.Cos(pondAngle), Center + PondRadius * Math.Sin(pondAngle), PondSize, MapCanvas.Deep);

                (int sx, int sy) = Polar(angle, StartRadius);
                canvas.Disc(sx, sy, StartClearRadius, MapCanvas.Land);
            }

            for (int player = 0; player < Players; player++)
            {
                double angle = player * 2 * Math.PI / Players;
                (int sx, int sy) = Polar(angle, StartRadius);
                canvas.AddStart(player, sx, sy);

                // Startovní sada: „ven“ = směr od středu mapy ke startu = úhel startu.
                AddAll(canvas, ResourceSites.ForStart(data, sx, sy, angle));

                // Klíčové místo mezi tímto a dalším hráčem (stejně daleko od obou):
                // velký zlatý důl a dva krystaly dračího skla.
                double keyAngle = angle + Math.PI / Players;
                (int kx, int ky) = Polar(keyAngle, ContestedRadius);
                canvas.AddDeposit(data.GetDepositType("gold_mine_large"), kx - 1, ky - 1);
                (int c1x, int c1y) = Polar(keyAngle, ContestedRadius + 4);
                (int c2x, int c2y) = Polar(keyAngle, ContestedRadius - 4);
                canvas.AddDeposit(data.GetDepositType("dragonglass_crystal"), c1x, c1y);
                canvas.AddDeposit(data.GetDepositType("dragonglass_crystal"), c2x, c2y);

                // Expanze: malé doly a lomy.
                double expansionAngle = angle + ExpansionAngleOffset;
                (int ex, int ey) = Polar(expansionAngle, ExpansionRadius);
                double ox = Math.Cos(expansionAngle);
                double oy = Math.Sin(expansionAngle);
                foreach ((string typeId, int outward, int side) in ExpansionDeposits)
                {
                    int x = ex + (int)Math.Round(outward * ox - side * oy);
                    int y = ey + (int)Math.Round(outward * oy + side * ox);
                    canvas.AddDeposit(data.GetDepositType(typeId), x, y);
                }

                // Perly v příkopu (mělká voda).
                AddNearest(canvas, data, "pearls", Polar(angle - 0.05, MoatMiddleRadius), (x, y) => canvas.Get(x, y) == MapCanvas.Shallow);
                AddNearest(canvas, data, "pearls", Polar(angle + 0.05, MoatMiddleRadius), (x, y) => canvas.Get(x, y) == MapCanvas.Shallow);

                // Mírné kopce (jen vzhled) vedle základny a na cestě ke středu.
                foreach ((double hillAngle, double hillRadius, double size, double height) in Hills)
                {
                    canvas.AddHill(Center + (hillRadius * Math.Cos(angle + hillAngle)), Center + (hillRadius * Math.Sin(angle + hillAngle)), size, height);
                }

                // Ryby: hluboká voda na okraji jezera (soused mělčina) a rybníka (soused souš).
                AddNearest(canvas, data, "fish", Polar(angle, LakeDeepRadius - 1), IsReachableDeepWater(canvas));
                AddNearest(canvas, data, "fish", Polar(angle + PondAngleOffset, PondRadius - PondSize), IsReachableDeepWater(canvas));
            }

            // Ostrov uprostřed: čtverec 2 × 2 krystalů přesně kolem středu mapy –
            // stejně daleko od všech startů, ale jen pro vodní a hybridní jednotky.
            for (int dy = -1; dy <= 0; dy++)
            {
                for (int dx = -1; dx <= 0; dx++)
                {
                    canvas.AddDeposit(data.GetDepositType("dragonglass_crystal"), (int)Center + dx, (int)Center + dy);
                }
            }
            return canvas;
        }

        /// <summary>
        /// Hluboká voda, která sousedí s mělčinou nebo souší – stavitel ryby
        /// vyloví ze sousední dlaždice (CLAUDE.md, „Perly a ryby“).
        /// </summary>
        private static Func<int, int, bool> IsReachableDeepWater(MapCanvas canvas)
        {
            return (x, y) => canvas.Get(x, y) == MapCanvas.Deep && canvas.HasNeighbour(x, y, MapCanvas.Shallow, MapCanvas.Land);
        }

        /// <summary>Přidá ložisko 1×1 na volnou dlaždici nejblíž bodu, která splňuje podmínku.</summary>
        private static void AddNearest(MapCanvas canvas, GameData data, string typeId, (int X, int Y) near, Func<int, int, bool> predicate)
        {
            (int x, int y) = canvas.FindNearest(near.X, near.Y, SearchRadius, (tx, ty) => predicate(tx, ty) && canvas.IsFree(tx, ty));
            canvas.AddDeposit(data.GetDepositType(typeId), x, y);
        }

        /// <summary>Přidá všechna ložiska ze seznamu.</summary>
        private static void AddAll(MapCanvas canvas, List<(DepositTypeDef Type, int X, int Y)> pieces)
        {
            foreach ((DepositTypeDef type, int px, int py) in pieces)
            {
                canvas.AddDeposit(type, px, py);
            }
        }

        /// <summary>
        /// True, pokud bod leží na některém z 8 hřbetů – paprsků pod úhly
        /// 22,5° + k·45° (přesně mezi sousedními hráči).
        /// </summary>
        private static bool IsOnRidge(double dx, double dy)
        {
            for (int k = 0; k < Players; k++)
            {
                double angle = (k + 0.5) * 2 * Math.PI / Players;
                double rx = Math.Cos(angle);
                double ry = Math.Sin(angle);
                double along = dx * rx + dy * ry;
                double across = Math.Abs(-dx * ry + dy * rx);
                if (along > 0 && across <= RidgeHalfWidth)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Dlaždice v polárních souřadnicích kolem středu mapy.</summary>
        private static (int X, int Y) Polar(double angle, double radius)
        {
            return ((int)Math.Floor(Center + radius * Math.Cos(angle)), (int)Math.Floor(Center + radius * Math.Sin(angle)));
        }
    }
}
