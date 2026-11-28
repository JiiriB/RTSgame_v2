using System;
using System.Collections.Generic;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Předpočítané oblasti dosažitelnosti: pro každý způsob pohybu, který
    /// hledá cestu (ground, naval, hybrid), dostane každá dlaždice číslo
    /// oblasti. Dvě dlaždice se stejným číslem jsou navzájem dosažitelné,
    /// různá čísla = mezi nimi cesta NEEXISTUJE.
    /// </summary>
    /// <remarks>
    /// <para>
    /// K čemu to je: hledání cesty (A*) k nedosažitelnému cíli by prošlo
    /// celou mapu, než by zjistilo, že cesta není – na mapě 1024 × 1024 milion
    /// dlaždic, klidně desítky milisekund pro JEDNU jednotku. S oblastmi stačí
    /// porovnat dvě čísla (O(1)) a nedosažitelný cíl rovnou nahradit nejbližším
    /// dosažitelným místem (úkol 3.1). Odborně: „connected components“
    /// (souvislé komponenty) mřížkového grafu.
    /// </para>
    /// <para>
    /// Číslování: 0 = <see cref="NoRegion"/> (dlaždice je pro tento způsob pohybu
    /// neprůchozí), oblasti 1, 2, 3… v pořadí, v jakém je najde průchod mapou
    /// po řádcích (y, pak x). DETERMINISMUS: stejná mapa dá vždy stejná čísla.
    /// </para>
    /// <para>
    /// Odvozená data – neukládají se do snapshotu ani do hashe, po načtení
    /// mapy se spočítají znovu (CLAUDE.md, sekce 2).
    /// </para>
    /// <para>
    /// Zatím počítá jen se statickým terénem. Budovy (blokují ground/naval/hybrid)
    /// přijdou v úkolu 4.2; typicky se řeší tak, že oblasti zůstanou
    /// terénní a budovy obchází až samotné hledání cesty – jinak by každá
    /// postavená zeď vyžadovala přepočet.
    /// </para>
    /// </remarks>
    public sealed class ReachabilityRegions
    {
        /// <summary>Číslo „oblasti“ neprůchozí dlaždice.</summary>
        public const int NoRegion = 0;

        /// <summary>
        /// Pro každý způsob pohybu pole čísel oblastí po řádcích
        /// (<c>y · Width + x</c>), nebo <c>null</c> pro způsob pohybu bez
        /// hledání cesty (air).
        /// </summary>
        private readonly int[]?[] regionsByMovement;

        /// <summary>
        /// Pro každý způsob pohybu velikosti oblastí v dlaždicích:
        /// <c>sizes[oblast]</c>; prvek 0 (<see cref="NoRegion"/>) je počet
        /// neprůchozích dlaždic.
        /// </summary>
        private readonly int[]?[] sizesByMovement;

        private readonly int width;
        private readonly int height;

        private ReachabilityRegions(int width, int height, int[]?[] regions, int[]?[] sizes)
        {
            this.width = width;
            this.height = height;
            regionsByMovement = regions;
            sizesByMovement = sizes;
        }

        /// <summary>True, pokud má způsob pohybu předpočítané oblasti (používá hledání cesty).</summary>
        public bool HasRegions(int movementIndex)
        {
            return (uint)movementIndex < (uint)regionsByMovement.Length && regionsByMovement[movementIndex] != null;
        }

        /// <summary>
        /// Číslo oblasti dlaždice pro způsob pohybu, nebo <see cref="NoRegion"/>,
        /// když je dlaždice pro tento způsob pohybu neprůchozí.
        /// </summary>
        /// <exception cref="InvalidOperationException">Pro způsob pohybu bez oblastí (air).</exception>
        /// <exception cref="ArgumentOutOfRangeException">Pro dlaždici mimo mapu.</exception>
        public int GetRegion(int movementIndex, int x, int y)
        {
            if ((uint)x >= (uint)width || (uint)y >= (uint)height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), "Dlaždice [" + x + ", " + y + "] je mimo mapu.");
            }

            return RegionsOf(movementIndex)[y * width + x];
        }

        /// <summary>Číslo oblasti dlaždice (viz <see cref="GetRegion(int, int, int)"/>).</summary>
        public int GetRegion(int movementIndex, TileCoord tile) => GetRegion(movementIndex, tile.X, tile.Y);

        /// <summary>Počet oblastí pro způsob pohybu (bez <see cref="NoRegion"/>).</summary>
        public int GetRegionCount(int movementIndex) => SizesOf(movementIndex).Length - 1;

        /// <summary>Počet dlaždic v oblasti (pro <see cref="NoRegion"/> počet neprůchozích dlaždic).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neexistující oblast.</exception>
        public int GetRegionSize(int movementIndex, int region)
        {
            int[] sizes = SizesOf(movementIndex);
            if ((uint)region >= (uint)sizes.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(region));
            }

            return sizes[region];
        }

        /// <summary>
        /// True, pokud se jednotka s daným způsobem pohybu může dostat z dlaždice
        /// <paramref name="from"/> na dlaždici <paramref name="to"/>. Obě musí být
        /// průchozí a ve stejné oblasti. Cena: dvě čtení z pole, O(1).
        /// </summary>
        public bool AreConnected(int movementIndex, TileCoord from, TileCoord to)
        {
            int a = GetRegion(movementIndex, from);
            return a != NoRegion && a == GetRegion(movementIndex, to);
        }

        /// <summary>
        /// Spočítá oblasti pro všechny způsoby pohybu s hledáním cesty.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Algoritmus „flood fill“ (vyplňování záplavou) do šířky (BFS):
        /// projdi mapu po řádcích; každá průchozí dosud neoznačená dlaždice
        /// založí novou oblast. Od ní se „rozlévej“ přes frontu: vyber dlaždici
        /// z fronty, každého průchozího neoznačeného SOUSEDA označ stejným číslem
        /// a přidej do fronty. Až je fronta prázdná, oblast je celá.
        /// Každá dlaždice se do fronty dostane nejvýš jednou (označuje se už
        /// při vložení), takže celkem O(počet dlaždic) a fronta velikosti mapy stačí.
        /// </para>
        /// <para>
        /// Proč fronta a ne rekurze: rekurzivní flood fill by na velké oblasti
        /// (milion dlaždic) přetekl zásobník (StackOverflowException – ten
        /// v .NET nejde zachytit a shodí celý program).
        /// </para>
        /// <para>
        /// Sousedé jsou jen 4 (vlevo, vpravo, nahoru, dolů), ne 8. Hledání cesty
        /// smí jít šikmo jen tehdy, když jsou volné OBĚ dlaždice, přes jejichž roh
        /// prochází (jinak by se jednotka „protáhla“ mezi dvěma skalami dotýkajícími
        /// se rohem). Za takového pravidla vyjdou souvislé oblasti při 8 směrech
        /// přesně stejně jako při 4 – a 4 směry jsou jednodušší a rychlejší.
        /// </para>
        /// <para>
        /// VÝKON: závisí na velikosti mapy – O(šířka · výška) pro každý způsob
        /// pohybu; mapa 1024 × 1024 se třemi způsoby ≈ 3 miliony dlaždic
        /// (desítky ms) a 4 MB paměti na způsob pohybu. Běží jen jednou při načtení mapy.
        /// </para>
        /// </remarks>
        internal static ReachabilityRegions Compute(Map map)
        {
            MovementRules movement = map.Movement;
            int width = map.Width;
            int height = map.Height;
            int tileCount = width * height;
            ReadOnlySpan<byte> terrain = map.TerrainSpan;

            var regions = new int[]?[movement.MovementTypes.Count];
            var sizes = new int[]?[movement.MovementTypes.Count];

            // Fronta se sdílí mezi způsoby pohybu – alokuje se jen jednou.
            var queue = new int[tileCount];

            for (int m = 0; m < movement.MovementTypes.Count; m++)
            {
                if (!movement.MovementTypes[m].UsesPathfinding)
                {
                    continue;
                }

                // Průchodnost podle typu terénu předem do malé tabulky,
                // ať se ve vnitřní smyčce nevolá GetSpeedPercent pro každou dlaždici.
                var passable = new bool[movement.TerrainTypes.Count];
                for (int t = 0; t < passable.Length; t++)
                {
                    passable[t] = movement.IsPassable(m, t);
                }

                var labels = new int[tileCount];
                var regionSizes = new List<int> { 0 };

                // DETERMINISMUS: pevné pořadí průchodu (po řádcích) → pevná čísla oblastí.
                for (int start = 0; start < tileCount; start++)
                {
                    if (!passable[terrain[start]])
                    {
                        regionSizes[NoRegion]++;
                        continue;
                    }

                    if (labels[start] != NoRegion)
                    {
                        continue;
                    }

                    int label = regionSizes.Count;
                    int size = FloodFill(start, label, width, height, terrain, passable, labels, queue);
                    regionSizes.Add(size);
                }

                regions[m] = labels;
                sizes[m] = regionSizes.ToArray();
            }

            return new ReachabilityRegions(width, height, regions, sizes);
        }

        /// <summary>
        /// Označí číslem <paramref name="label"/> celou oblast, do které patří
        /// dlaždice <paramref name="start"/>, a vrátí její velikost.
        /// </summary>
        private static int FloodFill(
            int start,
            int label,
            int width,
            int height,
            ReadOnlySpan<byte> terrain,
            bool[] passable,
            int[] labels,
            int[] queue)
        {
            int head = 0;
            int tail = 0;
            labels[start] = label;
            queue[tail++] = start;

            while (head < tail)
            {
                int current = queue[head++];
                int x = current % width;
                int y = current / width;

                // Sousedé v pevném pořadí: vlevo, vpravo, nahoru, dolů.
                // (Na výsledné oblasti pořadí vliv nemá, ale pevné je vždy lepší.)
                if (x > 0)
                {
                    Visit(current - 1, label, terrain, passable, labels, queue, ref tail);
                }

                if (x < width - 1)
                {
                    Visit(current + 1, label, terrain, passable, labels, queue, ref tail);
                }

                if (y > 0)
                {
                    Visit(current - width, label, terrain, passable, labels, queue, ref tail);
                }

                if (y < height - 1)
                {
                    Visit(current + width, label, terrain, passable, labels, queue, ref tail);
                }
            }

            // Každá označená dlaždice prošla frontou právě jednou → tail = velikost oblasti.
            return tail;
        }

        /// <summary>Označí a zařadí do fronty souseda, pokud je průchozí a ještě neoznačený.</summary>
        private static void Visit(
            int neighbour,
            int label,
            ReadOnlySpan<byte> terrain,
            bool[] passable,
            int[] labels,
            int[] queue,
            ref int tail)
        {
            if (labels[neighbour] == NoRegion && passable[terrain[neighbour]])
            {
                labels[neighbour] = label;
                queue[tail++] = neighbour;
            }
        }

        private int[] RegionsOf(int movementIndex)
        {
            return HasRegions(movementIndex)
                ? regionsByMovement[movementIndex]!
                : throw new InvalidOperationException("Způsob pohybu " + movementIndex + " nemá oblasti dosažitelnosti (nepoužívá hledání cesty).");
        }

        private int[] SizesOf(int movementIndex)
        {
            return HasRegions(movementIndex)
                ? sizesByMovement[movementIndex]!
                : throw new InvalidOperationException("Způsob pohybu " + movementIndex + " nemá oblasti dosažitelnosti (nepoužívá hledání cesty).");
        }
    }
}
