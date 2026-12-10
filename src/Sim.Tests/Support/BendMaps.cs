using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Syntetické mapy s lomenou chodbou pro testy uváznutí v ohybu (úkol 5.0).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Mapa 128 × 128 je celá ze skály kromě dvou místností a chodby ve tvaru
    /// „Z“ široké <c>width</c> dlaždic: z místnosti A doprava, v rohu
    /// <see cref="FirstBendX"/> nahoru, v rohu <see cref="SecondBendY"/> doprava
    /// do místnosti B. Oba ohyby jsou pravoúhlé – v nich se trasy sousedních
    /// jednotek sbíhají (příčina 1 z úkolu 5.0).
    /// </para>
    /// <para>
    /// Varianty prvního ohybu (<see cref="BendKind"/>): skála, les (stromy jsou
    /// ložiska 1×1 – pravidlo C je nepočítá, protože zmizí) a budova (pravidlo C
    /// budovy nevidí vůbec – vzniknou až za hry). Ve variantách les a budova
    /// pravidlo C úzký ohyb nezachytí – přesně ty situace, kvůli kterým nestačí
    /// „mapa nemá úzké průchody“.
    /// </para>
    /// </remarks>
    public static class BendMaps
    {
        /// <summary>Strana mapy.</summary>
        public const int Size = 128;

        /// <summary>Sloupec, ve kterém se chodba poprvé lomí nahoru (levý okraj svislé části).</summary>
        public const int FirstBendX = 70;

        /// <summary>Řádek vodorovné části u místnosti A (horní okraj).</summary>
        public const int FirstRowY = 100;

        /// <summary>Řádek, ve kterém se chodba podruhé lomí doprava (horní okraj horní vodorovné části).</summary>
        public const int SecondBendY = 40;

        /// <summary>Poloměr okolí prvního ohybu, kde se ve variantě „les“ skála nahradí stromy.</summary>
        private const int ForestRadius = 6;

        /// <summary>Levý horní roh budovy 4 × 4 ve variantě „budova“ – vnitřní roh prvního ohybu.</summary>
        private static readonly TileCoord BuildingOrigin = new TileCoord(FirstBendX - 4, FirstRowY - 4);

        /// <summary>Čím je tvořen první ohyb.</summary>
        public enum BendKind
        {
            /// <summary>Neprůchozí terén.</summary>
            Rock,

            /// <summary>Les – ložiska „tree“ 1×1 místo skály kolem ohybu.</summary>
            Trees,

            /// <summary>Vnitřní roh ohybu tvoří budova 4 × 4 (vytvoří ji <see cref="AddBuilding"/>).</summary>
            Building,
        }

        /// <summary>Střed místnosti A (start).</summary>
        public static TileCoord Start => new TileCoord(15, 102);

        /// <summary>Střed místnosti B (cíl).</summary>
        public static FixVec2 Target => new TileCoord(112, 42).Center;

        /// <summary>
        /// Sestaví mapu se chodbou šířky <paramref name="width"/> a prvním ohybem
        /// z <paramref name="kind"/>; s daty <paramref name="data"/> (null = skutečná data).
        /// </summary>
        public static Map Build(int width, BendKind kind, GameData? data = null)
        {
            var builder = new MapTextBuilder(Size, Size)
            {
                Name = "Ohyb",
                Surface = null,
                Terrain = (x, y) => IsOpen(x, y, width, kind) ? '.' : '#',
            };
            builder.Starts[0] = "0 " + Start.X + " " + Start.Y;

            if (kind == BendKind.Trees)
            {
                for (int y = FirstRowY - ForestRadius; y <= FirstRowY + width - 1 + ForestRadius; y++)
                {
                    for (int x = FirstBendX - ForestRadius; x <= FirstBendX + width - 1 + ForestRadius; x++)
                    {
                        if (!IsCorridor(x, y, width))
                        {
                            builder.Deposits.Add("tree " + x + " " + y);
                        }
                    }
                }
            }

            return MapLoader.Parse(builder.Build(), "ohyb.map", data ?? TestMaps.Data);
        }

        /// <summary>Ve variantě „budova“ postaví hotovou hlavní budovu hráče <paramref name="owner"/> do vnitřního rohu ohybu.</summary>
        public static void AddBuilding(World world, int owner)
        {
            BuildingDef main = TestMaps.Data.GetBuilding("elves_main_building");
            world.CreateBuilding(owner, main, BuildingOrigin);
        }

        /// <summary>Je dlaždice průchozí (místnost, chodba, les nebo místo budovy)?</summary>
        private static bool IsOpen(int x, int y, int width, BendKind kind)
        {
            bool roomA = x >= 4 && x <= 27 && y >= 86 && y <= 118;
            bool roomB = x >= 100 && x <= 123 && y >= 20 && y <= 60;
            if (roomA || roomB || IsCorridor(x, y, width))
            {
                return true;
            }

            if (kind == BendKind.Trees)
            {
                // Les leží na souši (stromy jsou ložiska, terén pod nimi je průchozí).
                return x >= FirstBendX - ForestRadius && x <= FirstBendX + width - 1 + ForestRadius
                    && y >= FirstRowY - ForestRadius && y <= FirstRowY + width - 1 + ForestRadius;
            }

            if (kind == BendKind.Building)
            {
                return x >= BuildingOrigin.X && x < BuildingOrigin.X + 4 && y >= BuildingOrigin.Y && y < BuildingOrigin.Y + 4;
            }

            return false;
        }

        /// <summary>Je dlaždice součástí chodby „Z“ šířky <paramref name="width"/>?</summary>
        private static bool IsCorridor(int x, int y, int width)
        {
            bool lower = y >= FirstRowY && y < FirstRowY + width && x >= 27 && x < FirstBendX + width;
            bool vertical = x >= FirstBendX && x < FirstBendX + width && y >= SecondBendY && y < FirstRowY + width;
            bool upper = y >= SecondBendY && y < SecondBendY + width && x >= FirstBendX && x <= 100;
            return lower || vertical || upper;
        }
    }
}
