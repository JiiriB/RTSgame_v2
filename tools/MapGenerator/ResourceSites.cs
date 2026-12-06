using System;
using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Tools.MapGenerator
{
    /// <summary>
    /// Rozmístění ložisek na testovacích mapách (CLAUDE.md, „Mapa a férovost“):
    /// STARTOVNÍ SADA u každého startu (1 velký zlatý důl, les, 1 velký
    /// kamenolom, 1 velký železný důl, 5 krystalů dračího skla, 5 keřů)
    /// a pomocné vzory pro expanze.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Startovní sada je zapsaná JEDNOU v místní soustavě startu:
    /// „ven“ = směr od středu mapy ke startu, „do boku“ = kolmo na něj.
    /// Mapa ji pro každý start otočí podle jeho směru – všichni hráči tak mají
    /// stejná ložiska ve stejné vzdálenosti (zaokrouhlení na dlaždice posune
    /// ložisko nejvýš o půl dlaždice, na součtu v okruhu férovosti to nic nemění).
    /// </para>
    /// <para>
    /// Krystaly a keře mají mezi sebou mezeru aspoň 2 dlaždice v místní
    /// soustavě, aby se po otočení a zaokrouhlení nikdy nespojily do jedné dlaždice.
    /// </para>
    /// </remarks>
    internal static class ResourceSites
    {
        /// <summary>Stromy háje (posuny od kotvy, NEotáčí se) – hustý shluk, smí tvořit úzký průchod.</summary>
        private static readonly (int Dx, int Dy)[] Grove =
        {
            (0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1), (1, 2),
        };

        /// <summary>
        /// Startovní sada: (typ ložiska, ven, do boku) = STŘED ložiska v místní
        /// soustavě startu. Typ <c>grove</c> = háj stromů (<see cref="Grove"/>).
        /// Všechna ložiska leží do ~24 dlaždic od startu – hluboko uvnitř okruhu
        /// férovosti (30) a s rezervou od sporných ložisek.
        /// </summary>
        private static readonly (string Type, int Out, int Side)[] StartSet =
        {
            ("gold_mine_large", -12, 6),
            ("stone_quarry_large", -10, -12),
            ("iron_mine_large", 12, 10),
            (GroveId, 14, -8),
            (GroveId, 2, 17),
            ("dragonglass_crystal", -8, -17),
            ("dragonglass_crystal", -5, -19),
            ("dragonglass_crystal", -2, -17),
            ("dragonglass_crystal", 1, -19),
            ("dragonglass_crystal", 4, -17),
            ("berry_bush", -18, 10),
            ("berry_bush", -16, 13),
            ("berry_bush", -19, 15),
            ("berry_bush", -14, 16),
            ("berry_bush", -17, 18),
        };

        /// <summary>Pseudo-typ startovní sady: háj stromů.</summary>
        private const string GroveId = "grove";

        /// <summary>
        /// Ložiska startovní sady pro start (sx, sy), jehož směr „ven od středu“
        /// má úhel <paramref name="outAngle"/> (radiány): seznam (typ, levý horní roh).
        /// </summary>
        public static List<(DepositTypeDef Type, int X, int Y)> ForStart(GameData data, int sx, int sy, double outAngle)
        {
            var pieces = new List<(DepositTypeDef Type, int X, int Y)>();
            double ox = Math.Cos(outAngle);
            double oy = Math.Sin(outAngle);
            foreach ((string typeId, int outward, int side) in StartSet)
            {
                // Otočení: „ven“ = (ox, oy), „do boku“ = (−oy, ox).
                // Math.Round zaokrouhluje k sudé (2,5 → 2, −2,5 → −2), takže
                // opačný směr dá přesně opačný posun – mapa pro 2 hráče zůstane souměrná.
                int cx = sx + (int)Math.Round((outward * ox) - (side * oy));
                int cy = sy + (int)Math.Round((outward * oy) + (side * ox));
                if (typeId == GroveId)
                {
                    AddPattern(pieces, data.GetDepositType("tree"), cx - 1, cy - 1, Grove);
                    continue;
                }

                DepositTypeDef type = data.GetDepositType(typeId);
                pieces.Add((type, cx - (type.Width / 2), cy - (type.Height / 2)));
            }

            return pieces;
        }

        /// <summary>Háj stromů s kotvou (x, y) – dřevo na expanzích.</summary>
        public static List<(DepositTypeDef Type, int X, int Y)> GroveAt(GameData data, int x, int y)
        {
            var pieces = new List<(DepositTypeDef Type, int X, int Y)>();
            AddPattern(pieces, data.GetDepositType("tree"), x, y, Grove);
            return pieces;
        }

        private static void AddPattern(List<(DepositTypeDef Type, int X, int Y)> pieces, DepositTypeDef type, int x, int y, (int Dx, int Dy)[] pattern)
        {
            foreach ((int dx, int dy) in pattern)
            {
                pieces.Add((type, x + dx, y + dy));
            }
        }
    }
}
