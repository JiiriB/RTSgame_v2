using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Znalost dynamické vrstvy mapy jednoho TÝMU: které objekty (ložiska,
    /// později budovy) si tým pamatuje a kde. Podle ní tým plánuje cesty
    /// (CLAUDE.md: „pathfinder neví víc než hráč“).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Stav</b> je seznam zapamatovaných objektů seřazený podle ID
    /// (<see cref="Objects"/>) – je v hashi i ve snapshotu.
    /// <b>Odvozená data</b> je pole <see cref="KnownAt"/> („ID známého objektu
    /// na dlaždici“, 0 = nic): sestaví se ze seznamu, kdykoli je potřeba,
    /// a po načtení hry se sestaví znovu. Pole má stejný tvar jako skutečnost
    /// (<see cref="ObstacleLayer"/>), takže hledání cesty i kolize čtou obojí
    /// stejným kódem – liší se jen zdroj.
    /// </para>
    /// <para>
    /// Zapamatované objekty se nepřekrývají (stejně jako skutečné). Když tým
    /// uvidí nový objekt, „zapomene“ všechny zapamatované, které by se s ním
    /// překrývaly: skutečné objekty se nepřekrývají, takže takový zapamatovaný
    /// objekt už nemůže existovat (logická dedukce, žádný únik informací).
    /// </para>
    /// <para>
    /// DETERMINISMUS: seznam je vždy seřazený podle ID (vkládá se na správné
    /// místo binárním hledáním), takže hash a snapshot nezávisí na pořadí,
    /// v jakém tým objekty viděl.
    /// </para>
    /// </remarks>
    public sealed class TeamKnowledge
    {
        private readonly List<KnownObject> objects = new List<KnownObject>();
        private readonly int width;
        private readonly int tileCount;

        /// <summary>Odvozené pole „ID známého objektu na dlaždici“ – vytvoří se líně.</summary>
        private int[]? knownAt;

        /// <summary>Vytvoří prázdnou znalost pro mapu daných rozměrů.</summary>
        internal TeamKnowledge(int width, int height)
        {
            this.width = width;
            tileCount = width * height;
        }

        /// <summary>Zapamatované objekty seřazené podle ID.</summary>
        public IReadOnlyList<KnownObject> Objects => objects;

        /// <summary>
        /// Pole „ID známého objektu na dlaždici“ (index = y × šířka + x, 0 = nic).
        /// Odvozená data; při prvním použití se sestaví ze seznamu objektů.
        /// </summary>
        /// <remarks>
        /// VÝKON: závisí na velikosti mapy – 4 B na dlaždici (512 × 512 → 1 MB
        /// na tým). Vytváří se jen pro týmy, které ho opravdu potřebují.
        /// </remarks>
        internal int[] KnownAt => knownAt ??= BuildKnownAt();

        /// <summary>Je odvozené pole už sestavené? (Dotazy prezentace ho nemají vynucovat zbytečně.)</summary>
        internal bool HasKnownAt => knownAt != null;

        /// <summary>
        /// Najde zapamatovaný objekt podle ID (binární hledání v seřazeném seznamu).
        /// </summary>
        /// <returns>Index v <see cref="Objects"/>, nebo záporné číslo (bitový doplněk místa pro vložení).</returns>
        internal int IndexOf(EntityId id)
        {
            int low = 0;
            int high = objects.Count - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) / 2);
                int compare = objects[middle].Id.CompareTo(id);
                if (compare == 0)
                {
                    return middle;
                }

                if (compare < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return ~low;
        }

        /// <summary>
        /// Tým VIDÍ skutečné ložisko: zapamatuje si ho (nebo aktualizuje
        /// zásobu). Dlaždice, jejichž průchodnost se pro tým změnila, přidá do
        /// <paramref name="changedTiles"/>.
        /// </summary>
        internal void See(ResourceDeposit deposit, List<int> changedTiles)
        {
            int index = IndexOf(deposit.Id);
            if (index >= 0)
            {
                // Objekty se nehýbou – stačí aktualizovat zásobu. Průchodnost beze změny.
                objects[index].Amount = deposit.Amount;
                return;
            }

            Remember(new KnownObject(deposit.Id, deposit.Type, deposit.Origin, deposit.Amount), changedTiles);
        }

        /// <summary>
        /// Tým VIDÍ skutečnou budovu (úkol 4.2): zapamatuje si ji (nebo
        /// aktualizuje vlastníka). Pravidla stejná jako u ložiska.
        /// </summary>
        internal void See(Building building, List<int> changedTiles)
        {
            int index = IndexOf(building.Id);
            if (index >= 0)
            {
                objects[index].OwnerId = building.OwnerId;
                return;
            }

            Remember(new KnownObject(building.Id, building.Type, building.Origin, building.OwnerId), changedTiles);
        }

        /// <summary>
        /// Najde zapamatovaný objekt podle ID (binární hledání v seřazeném seznamu).
        /// </summary>
        /// <returns>Záznam, nebo null, pokud ho tým nezná.</returns>
        public KnownObject? Find(EntityId id)
        {
            int index = IndexOf(id);
            return index >= 0 ? objects[index] : null;
        }

        /// <summary>
        /// Aktualizuje zapamatovanou zásobu ložiska (tým ho právě vidí a zásoba
        /// se změnila těžbou). Neznámé ID se ignoruje. Průchodnost se nemění.
        /// </summary>
        internal void UpdateAmount(EntityId id, int amount)
        {
            int index = IndexOf(id);
            if (index >= 0)
            {
                objects[index].Amount = amount;
            }
        }

        /// <summary>
        /// Tým zjistil, že zapamatovaný objekt už neexistuje: zapomene ho
        /// a uvolní jeho dlaždice (zapíše je do <paramref name="changedTiles"/>).
        /// Neznámé ID se ignoruje.
        /// </summary>
        internal void Forget(EntityId id, List<int> changedTiles)
        {
            int index = IndexOf(id);
            if (index < 0)
            {
                return;
            }

            KnownObject known = objects[index];
            objects.RemoveAt(index);
            if (knownAt != null)
            {
                Fill(known.Origin, known.Width, known.Height, ObstacleLayer.Empty, changedTiles);
            }
        }

        /// <summary>
        /// Zapamatuje si objekt bez ohledu na viditelnost – počáteční stav mapy,
        /// který znají všechny týmy (rozhodnutí úkolu 3.6). Volá jen <see cref="World"/>
        /// při vytvoření světa, kdy je seznam seřazený už pořadím ID.
        /// </summary>
        internal void AddInitial(ResourceDeposit deposit)
        {
            objects.Insert(~IndexOf(deposit.Id), new KnownObject(deposit.Id, deposit.Type, deposit.Origin, deposit.Amount));
            knownAt = null;
        }

        /// <summary>Přidá znalost do hashe: počet a objekty v pořadí ID.</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(objects.Count);
            foreach (KnownObject known in objects)
            {
                known.AddToHash(ref hasher);
            }
        }

        /// <summary>Zapíše znalost do snapshotu (odvozené pole ne).</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(objects.Count);
            foreach (KnownObject known in objects)
            {
                known.WriteTo(writer);
            }
        }

        /// <summary>Načte znalost ze snapshotu – přesný opak <see cref="WriteTo"/>.</summary>
        /// <exception cref="InvalidDataException">Při neplatných datech (pořadí, překryv).</exception>
        internal void ReadFrom(BinaryReader reader, Map map)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > tileCount)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet zapamatovaných objektů.");
            }

            objects.Clear();
            knownAt = null;
            for (int i = 0; i < count; i++)
            {
                KnownObject known = KnownObject.ReadFrom(reader, map);
                if (objects.Count > 0 && known.Id.Value <= objects[objects.Count - 1].Id.Value)
                {
                    throw new InvalidDataException("Snapshot má zapamatované objekty v neplatném pořadí.");
                }

                objects.Add(known);
            }

            // Kontrola překryvu: sestavení pole by jinak tiše přepsalo jeden objekt druhým.
            int[] tiles = KnownAt;
            int filled = 0;
            foreach (int id in tiles)
            {
                filled += id != ObstacleLayer.Empty ? 1 : 0;
            }

            int expected = 0;
            foreach (KnownObject known in objects)
            {
                expected += known.Width * known.Height;
            }

            if (filled != expected)
            {
                throw new InvalidDataException("Snapshot má překrývající se zapamatované objekty.");
            }
        }

        /// <summary>
        /// Zapíše nový záznam: zapomene zapamatované objekty, které by se s ním
        /// překrývaly (už neexistují – objekty se nepřekrývají), vloží záznam
        /// na místo podle ID a zapíše jeho dlaždice.
        /// </summary>
        private void Remember(KnownObject known, List<int> changedTiles)
        {
            int[] tiles = KnownAt;
            for (int y = known.Origin.Y; y < known.Origin.Y + known.Height; y++)
            {
                for (int x = known.Origin.X; x < known.Origin.X + known.Width; x++)
                {
                    int other = tiles[(y * width) + x];
                    if (other != ObstacleLayer.Empty)
                    {
                        Forget(new EntityId(other), changedTiles);
                    }
                }
            }

            objects.Insert(~IndexOf(known.Id), known);
            Fill(known.Origin, known.Width, known.Height, known.Id.Value, changedTiles);
        }

        /// <summary>Sestaví odvozené pole ze seznamu objektů.</summary>
        private int[] BuildKnownAt()
        {
            var tiles = new int[tileCount];
            foreach (KnownObject known in objects)
            {
                for (int y = known.Origin.Y; y < known.Origin.Y + known.Height; y++)
                {
                    for (int x = known.Origin.X; x < known.Origin.X + known.Width; x++)
                    {
                        tiles[(y * width) + x] = known.Id.Value;
                    }
                }
            }

            return tiles;
        }

        /// <summary>Zapíše hodnotu na dlaždice obdélníku a zaznamená je jako změněné.</summary>
        private void Fill(TileCoord origin, int rectWidth, int rectHeight, int value, List<int> changedTiles)
        {
            int[] tiles = KnownAt;
            for (int y = origin.Y; y < origin.Y + rectHeight; y++)
            {
                for (int x = origin.X; x < origin.X + rectWidth; x++)
                {
                    int index = (y * width) + x;
                    tiles[index] = value;
                    changedTiles.Add(index);
                }
            }
        }
    }
}
