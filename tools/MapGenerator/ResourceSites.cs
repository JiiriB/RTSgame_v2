using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Tools.MapGenerator
{
    /// <summary>
    /// „Naleziště“ suroviny na testovací mapě: z jakých ložisek se skládá
    /// a jak jsou rozmístěná kolem kotevního bodu. Strom a keř jsou malé
    /// (1 × 1, PROVIZORNÍ zásoba 100–150), proto je dřevo háj z několika
    /// stromů a jídlo trs keřů; doly a naleziště jsou jedno větší ložisko.
    /// </summary>
    internal static class ResourceSites
    {
        /// <summary>Stromy háje (posuny od kotvy) – hustý shluk, který blokuje průchod.</summary>
        private static readonly (int Dx, int Dy)[] Grove =
        {
            (0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1), (1, 2),
        };

        /// <summary>Keře s mezerami (posuny od kotvy).</summary>
        private static readonly (int Dx, int Dy)[] Bushes =
        {
            (0, 0), (2, 0), (1, 2),
        };

        /// <summary>
        /// Ložiska naleziště suroviny <paramref name="resource"/> s kotvou (x, y):
        /// seznam (typ, levý horní roh).
        /// </summary>
        public static List<(DepositTypeDef Type, int X, int Y)> For(GameData data, string resource, int x, int y)
        {
            var pieces = new List<(DepositTypeDef Type, int X, int Y)>();
            switch (resource)
            {
                case "wood":
                    AddPattern(pieces, data.GetDepositType("tree"), x, y, Grove);
                    break;
                case "food":
                    AddPattern(pieces, data.GetDepositType("berry_bush"), x, y, Bushes);
                    break;
                case "wealth":
                    pieces.Add((data.GetDepositType("gold_mine"), x, y));
                    break;
                case "stone":
                    pieces.Add((data.GetDepositType("stone_quarry"), x, y));
                    break;
                case "steel":
                    pieces.Add((data.GetDepositType("steel_mine"), x, y));
                    break;
                default:
                    pieces.Add((data.GetDepositType("dragonglass_vein"), x, y));
                    break;
            }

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
