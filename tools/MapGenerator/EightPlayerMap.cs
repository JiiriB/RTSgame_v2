using System;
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
    /// <item>Každý hráč má u základny všech 6 surovin; mezi příkopem a jezerem
    /// leží 8 sporných ložisek bohatství.</item>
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

        /// <summary>
        /// Naleziště kolem základny jako (surovina, posun ven od středu, posun do boku).
        /// Posuny se pro každého hráče otočí podle jeho směru – všichni mají stejné
        /// rozložení. Typy ložisek a zásoby určuje <see cref="ResourceSites"/> a data.
        /// </summary>
        private static readonly (string Resource, int Out, int Side)[] BaseDeposits =
        {
            ("wealth", -14, 6),
            ("wealth", -10, -12),
            ("wood", 8, 14),
            ("wood", 10, -10),
            ("wood", 0, 18),
            ("stone", -18, -2),
            ("stone", 16, 6),
            ("steel", 4, -18),
            ("dragonglass", -4, -20),
            ("food", -20, 14),
            ("food", 18, -4),
        };

        /// <summary>Vygeneruje mapu na plátno.</summary>
        /// <param name="data">Herní data (typy ložisek).</param>
        public static MapCanvas Build(GameData data)
        {
            var canvas = new MapCanvas(Size, Size);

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

                // Rybník kousek stranou od každé základny (pro vzhled a rozmanitost terénu).
                double pondAngle = angle + 0.21;
                canvas.DiscAt(Center + 232 * Math.Cos(pondAngle), Center + 232 * Math.Sin(pondAngle), 5, MapCanvas.Deep);

                (int sx, int sy) = Polar(angle, StartRadius);
                canvas.Disc(sx, sy, StartClearRadius, MapCanvas.Land);
            }

            for (int player = 0; player < Players; player++)
            {
                double angle = player * 2 * Math.PI / Players;
                (int sx, int sy) = Polar(angle, StartRadius);
                canvas.AddStart(player, sx, sy);

                double ox = Math.Cos(angle);
                double oy = Math.Sin(angle);
                foreach ((string resource, int outward, int side) in BaseDeposits)
                {
                    // Posun v místní soustavě hráče: „ven“ = (ox, oy), „do boku“ = (−oy, ox).
                    int x = sx + (int)Math.Round(outward * ox - side * oy);
                    int y = sy + (int)Math.Round(outward * oy + side * ox);
                    AddSite(canvas, data, resource, x, y);
                }

                (int cx, int cy) = Polar(angle + Math.PI / Players, ContestedRadius);
                AddSite(canvas, data, "wealth", cx, cy);
            }

            AddSite(canvas, data, "dragonglass", (int)Center - 5, (int)Center - 5);
            AddSite(canvas, data, "dragonglass", (int)Center + 3, (int)Center + 3);
            return canvas;
        }

        /// <summary>Přidá všechna ložiska naleziště suroviny s kotvou (x, y).</summary>
        private static void AddSite(MapCanvas canvas, GameData data, string resource, int x, int y)
        {
            foreach ((DepositTypeDef type, int px, int py) in ResourceSites.For(data, resource, x, y))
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
