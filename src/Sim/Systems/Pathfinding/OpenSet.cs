using System;

namespace Rts.Sim.Systems.Pathfinding
{
    /// <summary>
    /// Deterministická prioritní fronta (binární min-halda) dlaždic pro A*
    /// a Dijkstrův algoritmus. Vrací vždy prvek s NEJMENŠÍ trojicí
    /// (priorita, druhotný klíč, index dlaždice).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Binární halda: pole, ve kterém prvek na indexu i má potomky 2i+1 a 2i+2
    /// a žádný potomek není menší než rodič. Vložení „probublá“ nahoru,
    /// odebrání minima přesune poslední prvek na vrchol a ten „propadne“ dolů.
    /// Obojí O(log n).
    /// </para>
    /// <para>
    /// DETERMINISMUS: proč ne <c>System.Collections.Generic.PriorityQueue</c>?
    /// Při shodné prioritě dokumentace nezaručuje, který prvek vyjde dřív –
    /// závisí to na vnitřní implementaci, která se může změnit s verzí .NET.
    /// Tady je pořadí ÚPLNÉ: dva různé prvky nemají nikdy stejnou trojici,
    /// protože se liší aspoň indexem dlaždice (resp. jde o duplikát téže
    /// dlaždice se stejnou cenou, a pak je jedno, který vyjde první).
    /// </para>
    /// <para>
    /// Fronta neumí „snížit prioritu“ prvku. Místo toho se dlaždice při
    /// zlevnění vloží znovu a starý záznam se při vybrání přeskočí
    /// („lazy deletion“). Je to jednodušší a v praxi rychlejší.
    /// </para>
    /// </remarks>
    internal sealed class OpenSet
    {
        /// <summary>Počáteční kapacita; pole se pak zdvojnásobuje.</summary>
        private const int InitialCapacity = 256;

        private Entry[] items = new Entry[InitialCapacity];

        /// <summary>Počet prvků ve frontě.</summary>
        public int Count { get; private set; }

        /// <summary>Vyprázdní frontu (pole zůstává alokované pro další hledání).</summary>
        public void Clear() => Count = 0;

        /// <summary>Vloží dlaždici s prioritou a druhotným klíčem pro shodu.</summary>
        public void Push(long priority, long tieBreak, int tile)
        {
            if (Count == items.Length)
            {
                Array.Resize(ref items, items.Length * 2);
            }

            var entry = new Entry(priority, tieBreak, tile);
            int index = Count++;

            // Probublání nahoru: dokud je nový prvek menší než rodič, prohoď je.
            while (index > 0)
            {
                int parent = (index - 1) / 2;
                if (!Less(entry, items[parent]))
                {
                    break;
                }

                items[index] = items[parent];
                index = parent;
            }

            items[index] = entry;
        }

        /// <summary>Odebere nejmenší prvek. Vrací false, když je fronta prázdná.</summary>
        public bool TryPop(out long priority, out int tile)
        {
            if (Count == 0)
            {
                priority = 0;
                tile = -1;
                return false;
            }

            Entry top = items[0];
            priority = top.Priority;
            tile = top.Tile;

            Entry last = items[--Count];
            int index = 0;

            // Propadnutí dolů: poslední prvek jde na vrchol a klesá,
            // dokud je některý potomek menší.
            while (true)
            {
                int child = 2 * index + 1;
                if (child >= Count)
                {
                    break;
                }

                if (child + 1 < Count && Less(items[child + 1], items[child]))
                {
                    child++;
                }

                if (!Less(items[child], last))
                {
                    break;
                }

                items[index] = items[child];
                index = child;
            }

            if (Count > 0)
            {
                items[index] = last;
            }

            return true;
        }

        /// <summary>Úplné porovnání: priorita, pak druhotný klíč, pak index dlaždice.</summary>
        private static bool Less(Entry a, Entry b)
        {
            if (a.Priority != b.Priority)
            {
                return a.Priority < b.Priority;
            }

            if (a.TieBreak != b.TieBreak)
            {
                return a.TieBreak < b.TieBreak;
            }

            return a.Tile < b.Tile;
        }

        /// <summary>Jeden záznam fronty.</summary>
        private readonly struct Entry
        {
            public readonly long Priority;
            public readonly long TieBreak;
            public readonly int Tile;

            public Entry(long priority, long tieBreak, int tile)
            {
                Priority = priority;
                TieBreak = tieBreak;
                Tile = tile;
            }
        }
    }
}
