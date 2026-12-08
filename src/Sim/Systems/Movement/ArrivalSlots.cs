using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Cílová místa skupiny (pravidla 3.2 a 3.6–3.10, CLAUDE.md „Cílová místa
    /// a příchod skupiny“): kolem společného cíle je šestiúhelníková mřížka
    /// míst; jednotka si místo vezme až u cíle, co nejblíž středu na své straně.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč místa.</b> Bez překryvu jednotek (CLAUDE.md: „žádné trvalé
    /// překrývání“) se do jednoho bodu 200 jednotek nevejde. Vlastní místo je
    /// jednoznačné: jednotka dorazí, když na ně dojde. Je to i základ formací –
    /// formace jen jinak rozmístí místa (P.1).
    /// </para>
    /// <para>
    /// <b>Proč až u cíle (3.6, 3.7).</b> Úkol 3.5 nejdřív přiděloval místa hned
    /// při rozkazu. Každá jednotka pak celou cestu mířila „na svůj bod“ – skupina
    /// v chodbě široké 2 dlaždice zabrala oba pruhy jen proto, že místa u cíle
    /// leží v různých řádcích, a protijdoucí skupina neměla kam uhnout.
    /// Teď jde během cesty celá skupina jen ke společnému cíli (flow field / A*)
    /// a místo dostane jednotka, až vstoupí do okruhu příchodu
    /// (<see cref="ClusterRadius"/> + rezerva z dat).
    /// </para>
    /// <para>
    /// <b>Plnění od středu (3.8) – výběr místa „elipsou“.</b> Přicházející
    /// jednotka dostane volné místo s nejmenším součtem vzdáleností
    /// |místo − střed| + |místo − jednotka|. Body se stejným součtem leží na
    /// elipse s ohnisky ve středu a v jednotce; nejmenší součet (= vzdálenost
    /// jednotka–střed) mají místa přímo na spojnici. Jednotka si tak vezme
    /// místo co nejblíž středu NA SVÉ STRANĚ shluku a nikdo neprochází stojícím
    /// davem; místa na odvrácené straně (součet větší o ~2× poloměr shluku)
    /// se obsadí až nakonec. Shluk se plní zevnitř ven podél každého směru
    /// příchodu.
    /// Zamítnutá alternativa (doslovné „nejbližší volné místo ke středu“, při
    /// shodě kruhu nejbližší k jednotce): při proudu jednotek z jedné strany
    /// dostávaly pozdější jednotky volná vnitřní místa na odvrácené straně,
    /// šly přes střed, odsouvaly dorazivší (ti se podle pravidla 4.8 nevracejí)
    /// a střed shluku se vyprázdnil – medián vzdálenosti od cíle u davu 200
    /// jednotek 8,7 dlaždice místo 5,9 (měření, tools/Benchmark arrival).
    /// </para>
    /// <para>
    /// <b>Jen dosažitelná místa (3.10).</b> Místa se tvoří jen na průchozích
    /// dlaždicích ve STEJNÉ oblasti dosažitelnosti jako cíl, takže u zdi nebo
    /// na břehu se shluk „rozleje“ na přístupnou stranu. Rozteč = 2 × největší
    /// poloměr skupiny + <see cref="MovementTuning.SlotGap"/>. (Až bude mlha
    /// války – úkol 3.6 v TASKS.md –, místo statické oblasti rozhodne znalost týmu.)
    /// </para>
    /// <para>
    /// DETERMINISMUS: mřížka v pevném pořadí, řazení podle celočíselné
    /// vzdálenosti s jednoznačnou shodou (řádek, sloupec), výběr místa podle
    /// celočíselného součtu (odmocnina přes <see cref="Fix.Sqrt"/>), při shodě
    /// nižší index. Žádný float, √3/2 je zlomek.
    /// </para>
    /// </remarks>
    internal static class ArrivalSlots
    {
        /// <summary>√3/2 jako zlomek (887/1024 ≈ 0,8662; přesně 0,8660…).</summary>
        private static readonly Fix RowFactor = Fix.FromFraction(887, 1024);

        /// <summary>
        /// Poloměr kruhu, do kterého se vejde n jednotek v šestiúhelníkovém
        /// uspořádání, v násobcích rozteče a √n: každé místo zabere plochu
        /// (√3/2)·s², kruh πr² → r = s·√(n·√3/(2π)) ≈ 0,525·s·√n.
        /// </summary>
        private static readonly Fix ClusterFactor = Fix.FromFraction(525, 1000);

        /// <summary>
        /// Poloměr shluku n jednotek s roztečí <paramref name="spacing"/> –
        /// roste s √n (pravidlo 3.3). Pro n = 0 je nula.
        /// </summary>
        public static Fix ClusterRadius(Fix spacing, int count)
        {
            if (count <= 0)
            {
                return Fix.Zero;
            }

            return spacing * ClusterFactor * Fix.Sqrt(Fix.FromInt(count));
        }

        /// <summary>
        /// Najde <paramref name="count"/> cílových míst kolem bodu <paramref name="center"/>.
        /// </summary>
        /// <param name="map">Mapa.</param>
        /// <param name="movementIndex">Způsob pohybu skupiny.</param>
        /// <param name="ignoresTerrain">True pro letce – terén je neomezuje.</param>
        /// <param name="center">Cílový bod (dosažitelný).</param>
        /// <param name="count">Počet jednotek.</param>
        /// <param name="spacing">Rozteč míst (2 × největší poloměr + mezera).</param>
        /// <returns>
        /// Pozice míst seřazené od nejbližšího ke středu. Když jich v oblasti
        /// není dost (malý ostrov), zbylá místa jsou střed – jednotky na nich
        /// dorazí zálohou 3.9 u shluku.
        /// </returns>
        public static FixVec2[] Generate(Map map, int movementIndex, bool ignoresTerrain, FixVec2 center, int count, Fix spacing)
        {
            if (spacing <= Fix.Zero)
            {
                spacing = Fix.One;
            }

            int region = ignoresTerrain ? 0 : map.Regions.GetRegion(movementIndex, TileCoord.FromPosition(center));
            Fix rowStep = spacing * RowFactor;
            var slots = new FixVec2[count];
            int found = 0;

            // Poloměr hledání (v řádcích/sloupcích mřížky) roste, dokud není dost
            // míst – u zdi nebo na úzkém poloostrově jich kolem cíle může chybět.
            int maxRings = (map.Width + map.Height) * 2;
            for (int rings = Rings(count); found < count; rings *= 2)
            {
                var candidates = new List<SlotCandidate>();
                for (int row = -rings; row <= rings; row++)
                {
                    Fix y = center.Y + (rowStep * row);
                    Fix rowShift = (row & 1) != 0 ? spacing / 2 : Fix.Zero;
                    for (int column = -rings; column <= rings; column++)
                    {
                        var position = new FixVec2(center.X + (spacing * column) + rowShift, y);
                        if (!map.IsInside(position))
                        {
                            continue;
                        }

                        if (!ignoresTerrain)
                        {
                            TileCoord tile = TileCoord.FromPosition(position);
                            if (!map.IsPassable(movementIndex, tile.X, tile.Y) || map.Regions.GetRegion(movementIndex, tile) != region)
                            {
                                continue;
                            }
                        }

                        candidates.Add(new SlotCandidate(Separation.RawLengthSquared(position - center), row, column, position));
                    }
                }

                // DETERMINISMUS: List.Sort není stabilní, proto úplné porovnání
                // (vzdálenost, řádek, sloupec) – dvě místa se nikdy neshodují ve všem.
                candidates.Sort(SlotCandidate.Compare);
                found = System.Math.Min(count, candidates.Count);
                for (int i = 0; i < found; i++)
                {
                    slots[i] = candidates[i].Position;
                }

                if (rings >= maxRings)
                {
                    break;
                }
            }

            for (int i = found; i < count; i++)
            {
                slots[i] = center;
            }

            return slots;
        }

        /// <summary>
        /// Vybere volné místo pro jednotku na pozici <paramref name="unitPosition"/>
        /// (pravidlo 3.8, výběr „elipsou“ – viz poznámka u třídy): nejmenší
        /// |místo − střed| + |místo − jednotka|, při shodě nižší index (blíž středu).
        /// </summary>
        /// <remarks>
        /// Místo na dlaždici se známou překážkou týmu (<paramref name="knownObstacles"/>)
        /// se přeskočí – pravidlo 3.10 „jen dosažitelná místa podle znalosti týmu“.
        /// Rozložení míst samo je statické (cache podle rozkazu), znalost se
        /// uplatní až při výběru, takže se cache nemusí při změně znalosti mazat.
        /// </remarks>
        /// <param name="slots">Rozložení míst.</param>
        /// <param name="occupied">Obsazená místa.</param>
        /// <param name="unitPosition">Pozice jednotky.</param>
        /// <param name="center">Střed rozkazu.</param>
        /// <param name="knownObstacles">Známé překážky týmu, nebo null (letci).</param>
        /// <param name="mapWidth">Šířka mapy (index dlaždice v <paramref name="knownObstacles"/>).</param>
        /// <param name="candidateCount">
        /// Kolik prvních (nejbližších ke středu) míst připadá v úvahu – u běžného
        /// rozkazu všechna, u sdílené skupiny bodu shromáždění jen tolik, kolik má
        /// skupina jednotek (úkol 4.4).
        /// </param>
        /// <returns>Index místa, nebo <see cref="Entity.NoSlot"/>, když je vše obsazené.</returns>
        public static int Choose(FixVec2[] slots, bool[] occupied, FixVec2 unitPosition, FixVec2 center, int[]? knownObstacles, int mapWidth, int candidateCount)
        {
            int best = Entity.NoSlot;
            long bestCost = long.MaxValue;
            int count = System.Math.Min(candidateCount, slots.Length);
            for (int i = 0; i < count; i++)
            {
                if (occupied[i])
                {
                    continue;
                }

                if (knownObstacles != null)
                {
                    TileCoord tile = TileCoord.FromPosition(slots[i]);
                    if (knownObstacles[(tile.Y * mapWidth) + tile.X] != ObstacleLayer.Empty)
                    {
                        continue;
                    }
                }

                long cost = FixVec2.Distance(slots[i], center).Raw + FixVec2.Distance(slots[i], unitPosition).Raw;

                // Ostrá nerovnost: při shodě zůstane dřívější (nižší) index.
                if (cost < bestCost)
                {
                    best = i;
                    bestCost = cost;
                }
            }

            return best;
        }

        /// <summary>Počáteční poloměr hledání: šestiúhelník s r kruhy má 3r(r+1)+1 míst.</summary>
        private static int Rings(int count)
        {
            int rings = 1;
            while ((3 * rings * (rings + 1)) + 1 < count)
            {
                rings++;
            }

            return rings + 1;
        }

        /// <summary>Kandidát na cílové místo s klíčem pro řazení.</summary>
        private readonly struct SlotCandidate
        {
            public SlotCandidate(long distanceSquared, int row, int column, FixVec2 position)
            {
                DistanceSquared = distanceSquared;
                Row = row;
                Column = column;
                Position = position;
            }

            public long DistanceSquared { get; }

            public int Row { get; }

            public int Column { get; }

            public FixVec2 Position { get; }

            /// <summary>Úplné pořadí: vzdálenost, pak řádek, pak sloupec.</summary>
            public static int Compare(SlotCandidate a, SlotCandidate b)
            {
                if (a.DistanceSquared != b.DistanceSquared)
                {
                    return a.DistanceSquared < b.DistanceSquared ? -1 : 1;
                }

                if (a.Row != b.Row)
                {
                    return a.Row < b.Row ? -1 : 1;
                }

                return a.Column.CompareTo(b.Column);
            }
        }
    }
}
