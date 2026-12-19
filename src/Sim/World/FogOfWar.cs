using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Mlha války a znalost týmů (CLAUDE.md, „Mlha války a znalost týmu“):
    /// co který tým právě vidí, co už prozkoumal a jak si pamatuje
    /// dynamickou vrstvu mapy. Vše je po TÝMECH – spoluhráči sdílejí výhled i znalost.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Viditelnost – počítání pohledů (reference counting).</b> Pro každý tým
    /// a dlaždici se drží počet jednotek, v jejichž kruhu výhledu dlaždice leží.
    /// Dlaždice je viditelná, když je počet &gt; 0. Jednotka, která přejde na jinou
    /// dlaždici, přičte +1 na svůj nový kruh a −1 ze starého („razítkování“).
    /// Cena je úměrná jen ploše kruhů jednotek, které se POHNULY – nezávisí na
    /// velikosti mapy ani na počtu stojících jednotek. Alternativa „každý krok
    /// spočítat viditelnost celé mapy znovu“ by stála 8 týmů × 262 144 dlaždic
    /// (512 × 512) za krok a byla by zbytečná, protože se většina nemění.
    /// </para>
    /// <para>
    /// Kruh výhledu: dlaždice je vidět, když její STŘED leží v kruhu o poloměru
    /// <c>sight_range</c> kolem středu dlaždice jednotky (rozhodnutí úkolu 3.6;
    /// terén výhled zatím neblokuje). Střed dlaždice místo přesné pozice
    /// jednotky = razítko se mění jen při přechodu na jinou dlaždici.
    /// </para>
    /// <para>
    /// <b>Stav vs. odvozená data.</b> Počty pohledů jsou ODVOZENÉ (dají se
    /// spočítat z pozic jednotek) – nejsou v hashi ani ve snapshotu. Příznak
    /// „prozkoumáno“ a znalost týmu (<see cref="TeamKnowledge"/>) jsou STAV
    /// (historie, z pozic odvodit nejde).
    /// </para>
    /// <para>
    /// <b>Invariant:</b> na každé dlaždici, která je podle počtů viditelná, je
    /// znalost týmu ve shodě se skutečností. Udržuje ho <see cref="Systems.VisionSystem"/>:
    /// sladí znalost na každé NOVĚ viditelné dlaždici a při každé změně skutečnosti
    /// na viditelné dlaždici. Díky invariantu dá první přepočet po načtení hry
    /// (počty se razítkují celé znovu) stejný výsledek jako běžící hra – jen
    /// „potvrdí“ shodu, která už platí.
    /// </para>
    /// <para>
    /// VÝKON: závisí na velikosti mapy – na tým 2 B (počty) + 1 bit
    /// (prozkoumáno) + 4 B (znalost) na dlaždici; pole se vytvoří až pro tým,
    /// který je opravdu potřebuje. Přepočet viditelnosti závisí jen na počtu
    /// pohnutých jednotek a ploše jejich kruhů.
    /// </para>
    /// </remarks>
    public sealed class FogOfWar
    {
        /// <summary>Počet týmů (= nejvyšší počet hráčů).</summary>
        public const int TeamCount = Map.MaxPlayers;

        /// <summary>Bitů v jednom slově bitové mapy „prozkoumáno“.</summary>
        private const int BitsPerWord = 64;

        /// <summary>Posun pro dělení 64 (index slova).</summary>
        private const int WordShift = 6;

        /// <summary>Maska pro zbytek po dělení 64 (bit ve slově).</summary>
        private const int BitMask = BitsPerWord - 1;

        private readonly int width;
        private readonly int height;
        private readonly int tileCount;
        private readonly ObstacleLayer obstacles;
        private readonly TeamKnowledge[] knowledge = new TeamKnowledge[TeamCount];

        /// <summary>STAV: bitová mapa „prozkoumáno“ pro každý tým (null = nic neprozkoumal).</summary>
        private readonly ulong[]?[] explored = new ulong[]?[TeamCount];

        /// <summary>ODVOZENÉ: počet pohledů na dlaždici pro každý tým (null = nikdo z týmu nerazítkoval).</summary>
        private readonly ushort[]?[] viewCounts = new ushort[]?[TeamCount];

        /// <summary>ODVOZENÉ: razítka jednotek seřazená podle ID (kde a s jakým kruhem jednotka „vidí“).</summary>
        private List<ViewerStamp> stamps = new List<ViewerStamp>();

        /// <summary>Druhý seznam pro slévání razítek (aby se nealokovalo každý krok).</summary>
        private List<ViewerStamp> nextStamps = new List<ViewerStamp>();

        /// <summary>
        /// Cache tvarů kruhů podle poloměru (Fix.Raw → dvojice dx, dy).
        /// Slovník slouží jen k vyhledávání, nikdy se neiteruje.
        /// </summary>
        private readonly Dictionary<long, int[]> circles = new Dictionary<long, int[]>();

        /// <summary>
        /// Pomocné seznamy: dlaždice, které se v posledním razítkování nově staly
        /// viditelnými a leží na nich skutečný nebo zapamatovaný objekt.
        /// </summary>
        private readonly List<int>[] newlyVisible = new List<int>[TeamCount];

        /// <summary>Vytvoří mlhu války pro mapu; znalost všech týmů začíná prázdná.</summary>
        internal FogOfWar(Map map, ObstacleLayer obstacles)
        {
            width = map.Width;
            height = map.Height;
            tileCount = width * height;
            this.obstacles = obstacles;
            for (int team = 0; team < TeamCount; team++)
            {
                knowledge[team] = new TeamKnowledge(width, height);
                newlyVisible[team] = new List<int>();
            }
        }

        /// <summary>Znalost týmu <paramref name="team"/>.</summary>
        public TeamKnowledge GetKnowledge(int team) => knowledge[team];

        /// <summary>
        /// Viditelnost dlaždice pro tým. Čte jen to, co je spočítané – nic
        /// nepřepočítává (prezentace stav jen čte). Po načtení hry jsou počty
        /// pohledů spočítané až na začátku prvního kroku simulace (sladění
        /// viditelnosti v <see cref="Simulation.Step"/>); do té doby hlásí
        /// prozkoumané dlaždice jako <see cref="TileVisibility.Explored"/>.
        /// </summary>
        public TileVisibility GetVisibility(int team, TileCoord tile)
        {
            if ((uint)tile.X >= (uint)width || (uint)tile.Y >= (uint)height)
            {
                return TileVisibility.Unexplored;
            }

            int index = (tile.Y * width) + tile.X;
            if (IsVisible(team, index))
            {
                return TileVisibility.Visible;
            }

            ulong[]? bits = explored[team];
            return bits != null && (bits[index >> WordShift] & (1UL << (index & BitMask))) != 0
                ? TileVisibility.Explored
                : TileVisibility.Unexplored;
        }

        /// <summary>Je dlaždice s indexem <paramref name="index"/> pro tým právě vidět?</summary>
        internal bool IsVisible(int team, int index)
        {
            ushort[]? counts = viewCounts[team];
            return counts != null && counts[index] != 0;
        }

        /// <summary>Nově viditelné dlaždice s objektem z posledního <see cref="Restamp"/>.</summary>
        internal List<int> NewlyVisible(int team) => newlyVisible[team];

        /// <summary>
        /// Přerazítkuje kruhy výhledu jednotek a budov („pozorovatelů“), které
        /// od minula změnily dlaždici, tým nebo dohled; pozorovatelé, kteří
        /// zmizeli, razítko sundají. Nově viditelné dlaždice označí jako
        /// prozkoumané a ty, na kterých leží skutečný nebo zapamatovaný objekt,
        /// zapíše do <see cref="NewlyVisible"/>.
        /// </summary>
        /// <remarks>
        /// Slévání (merge) seřazených seznamů podle ID: entity a budovy (obě
        /// seřazené, ID ze společné řady) se slijí do jednoho proudu
        /// pozorovatelů a ten se slévá se seznamem razítek. O(počet
        /// pozorovatelů), bez slovníku. DETERMINISMUS: pořadí zpracování je
        /// pevné (ID vzestupně); výsledné počty na pořadí nezáleží (sčítání je
        /// komutativní) a znalost se pak slaďuje množinově.
        /// </remarks>
        internal void Restamp(World world)
        {
            for (int team = 0; team < TeamCount; team++)
            {
                newlyVisible[team].Clear();
            }

            IReadOnlyList<Entity> entities = world.Entities;
            IReadOnlyList<Building> buildings = world.Buildings;
            nextStamps.Clear();
            int j = 0;
            int e = 0;
            int b = 0;
            while (e < entities.Count || b < buildings.Count)
            {
                // Další pozorovatel = ten s menším ID (jednotka, nebo budova).
                ViewerStamp wanted;
                if (b >= buildings.Count || (e < entities.Count && entities[e].Id.Value < buildings[b].Id.Value))
                {
                    Entity entity = entities[e++];
                    TileCoord tile = TileCoord.FromPosition(entity.Position);
                    wanted = new ViewerStamp(entity.Id.Value, world.TeamOf(entity.OwnerId), (tile.Y * width) + tile.X, entity.SightRange.Raw);
                }
                else
                {
                    Building building = buildings[b++];
                    TileCoord tile = building.ViewTile;
                    wanted = new ViewerStamp(building.Id.Value, world.TeamOf(building.OwnerId), (tile.Y * width) + tile.X, building.Type.SightRange.Raw);
                }

                // Razítka pozorovatelů, kteří mezitím zmizeli (nižší ID než současný).
                while (j < stamps.Count && stamps[j].EntityId < wanted.EntityId)
                {
                    Unstamp(stamps[j]);
                    j++;
                }

                if (j < stamps.Count && stamps[j].EntityId == wanted.EntityId)
                {
                    ViewerStamp old = stamps[j];
                    j++;
                    if (old.Equals(wanted))
                    {
                        nextStamps.Add(old);
                        continue;
                    }

                    // Nejdřív nový kruh, pak sundat starý: dlaždice v průniku
                    // obou kruhů tak nikdy nespadnou na 0 a nehlásí se jako „nové“.
                    Stamp(wanted);
                    Unstamp(old);
                }
                else
                {
                    Stamp(wanted);
                }

                nextStamps.Add(wanted);
            }

            while (j < stamps.Count)
            {
                Unstamp(stamps[j]);
                j++;
            }

            (stamps, nextStamps) = (nextStamps, stamps);
        }

        /// <summary>Přidá do hashe stav mlhy: „prozkoumáno“ a znalost každého týmu.</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            for (int team = 0; team < TeamCount; team++)
            {
                ulong[]? bits = explored[team];
                hasher.Add(bits != null);
                if (bits != null)
                {
                    foreach (ulong word in bits)
                    {
                        hasher.Add(word);
                    }
                }

                knowledge[team].AddToHash(ref hasher);
            }
        }

        /// <summary>Zapíše stav mlhy do snapshotu (počty pohledů ne – jsou odvozené).</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            for (int team = 0; team < TeamCount; team++)
            {
                ulong[]? bits = explored[team];
                writer.Write(bits != null);
                if (bits != null)
                {
                    foreach (ulong word in bits)
                    {
                        writer.Write(word);
                    }
                }

                knowledge[team].WriteTo(writer);
            }
        }

        /// <summary>Načte stav mlhy ze snapshotu – přesný opak <see cref="WriteTo"/>.</summary>
        internal void ReadFrom(BinaryReader reader, Map map)
        {
            for (int team = 0; team < TeamCount; team++)
            {
                if (reader.ReadBoolean())
                {
                    ulong[] bits = new ulong[WordCount];
                    for (int i = 0; i < bits.Length; i++)
                    {
                        bits[i] = reader.ReadUInt64();
                    }

                    explored[team] = bits;
                }

                knowledge[team].ReadFrom(reader, map);
            }
        }

        /// <summary>Počet 64bitových slov bitové mapy pro celou mapu.</summary>
        private int WordCount => (tileCount + BitMask) >> WordShift;

        /// <summary>Přičte kruh výhledu: +1 na každou dlaždici kruhu uvnitř mapy.</summary>
        private void Stamp(ViewerStamp stamp)
        {
            int team = stamp.Team;
            ushort[] counts = viewCounts[team] ??= new ushort[tileCount];
            ulong[] bits = explored[team] ??= new ulong[WordCount];
            int[] known = knowledge[team].KnownAt;
            int[] real = obstacles.Tiles;
            List<int> fresh = newlyVisible[team];

            int[] circle = GetCircle(stamp.RadiusRaw);
            int cx = stamp.Tile % width;
            int cy = stamp.Tile / width;
            for (int k = 0; k < circle.Length; k += 2)
            {
                int x = cx + circle[k];
                int y = cy + circle[k + 1];
                if ((uint)x >= (uint)width || (uint)y >= (uint)height)
                {
                    continue;
                }

                int index = (y * width) + x;
                int count = counts[index];
                if (count == ushort.MaxValue)
                {
                    // 65 535 jednotek jednoho týmu na jedné dlaždici nastat nemůže (limit populace).
                    throw new InvalidOperationException("Přetečení počtu pohledů na dlaždici " + index + ".");
                }

                counts[index] = (ushort)(count + 1);
                if (count == 0)
                {
                    bits[index >> WordShift] |= 1UL << (index & BitMask);
                    if (real[index] != ObstacleLayer.Empty || known[index] != ObstacleLayer.Empty)
                    {
                        fresh.Add(index);
                    }
                }
            }
        }

        /// <summary>Odečte kruh výhledu (−1 na každou dlaždici kruhu uvnitř mapy).</summary>
        private void Unstamp(ViewerStamp stamp)
        {
            ushort[] counts = viewCounts[stamp.Team]
                ?? throw new InvalidOperationException("Razítko týmu bez počtů pohledů – chyba v kódu.");
            int[] circle = GetCircle(stamp.RadiusRaw);
            int cx = stamp.Tile % width;
            int cy = stamp.Tile / width;
            for (int k = 0; k < circle.Length; k += 2)
            {
                int x = cx + circle[k];
                int y = cy + circle[k + 1];
                if ((uint)x < (uint)width && (uint)y < (uint)height)
                {
                    counts[(y * width) + x]--;
                }
            }
        }

        /// <summary>
        /// Tvar kruhu o poloměru <paramref name="radiusRaw"/> (Fix.Raw): dvojice
        /// (dx, dy) všech dlaždic, jejichž střed leží v kruhu kolem středu dlaždice 0, 0.
        /// </summary>
        /// <remarks>
        /// Podmínka dx² + dy² ≤ r² se počítá v celých číslech: dx a dy jsou
        /// v dlaždicích, r v jednotkách 1/1024 dlaždice, takže
        /// (dx² + dy²) × 1024² ≤ r.Raw². Žádné odmocniny, žádný float.
        /// </remarks>
        private int[] GetCircle(long radiusRaw)
        {
            if (circles.TryGetValue(radiusRaw, out int[]? circle))
            {
                return circle;
            }

            int reach = (int)(radiusRaw / Fix.Scale);
            long limit = radiusRaw * radiusRaw;
            var offsets = new List<int>();
            for (int dy = -reach; dy <= reach; dy++)
            {
                for (int dx = -reach; dx <= reach; dx++)
                {
                    long distance = (((long)dx * dx) + ((long)dy * dy)) * Fix.Scale * Fix.Scale;
                    if (distance <= limit)
                    {
                        offsets.Add(dx);
                        offsets.Add(dy);
                    }
                }
            }

            circle = offsets.ToArray();
            circles.Add(radiusRaw, circle);
            return circle;
        }

        /// <summary>
        /// Razítko jednotky: kde (dlaždice, tým) a jak daleko (poloměr) naposledy
        /// přičetla svůj kruh výhledu. Odvozená data.
        /// </summary>
        private readonly struct ViewerStamp : IEquatable<ViewerStamp>
        {
            public ViewerStamp(int entityId, int team, int tile, long radiusRaw)
            {
                EntityId = entityId;
                Team = team;
                Tile = tile;
                RadiusRaw = radiusRaw;
            }

            public int EntityId { get; }

            public int Team { get; }

            public int Tile { get; }

            public long RadiusRaw { get; }

            public bool Equals(ViewerStamp other)
            {
                return EntityId == other.EntityId && Team == other.Team && Tile == other.Tile && RadiusRaw == other.RadiusRaw;
            }

            public override bool Equals(object? obj) => obj is ViewerStamp other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(EntityId, Team, Tile, RadiusRaw);
        }
    }
}
