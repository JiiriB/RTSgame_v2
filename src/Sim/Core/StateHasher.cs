namespace Rts.Sim.Core
{
    /// <summary>
    /// Postupný výpočet 64bitového hashe FNV-1a ze stavu simulace.
    /// Do hasheru se postupně „přidávají“ čísla a <see cref="Value"/> je výsledek.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Princip FNV-1a: začni s pevnou hodnotou (offset basis) a pro každý bajt
    /// vstupu udělej <c>hash = (hash XOR bajt) · prvočíslo</c>. Je to jednoduchý,
    /// rychlý a hlavně PŘESNĚ SPECIFIKOVANÝ hash – na rozdíl od
    /// <c>GetHashCode()</c>, které je u <c>string</c> a dalších typů v .NET
    /// náhodně solené pro každé spuštění programu.
    /// </para>
    /// <para>
    /// Není kryptografický (dá se úmyslně zfalšovat). Pro detekci desyncu
    /// to nevadí – hledáme náhodné chyby, ne útočníka.
    /// </para>
    /// <para>
    /// DETERMINISMUS: čísla se rozkládají na bajty explicitně v pořadí
    /// little-endian (nejnižší bajt první), takže výsledek nezávisí na tom,
    /// jak CPU ukládá čísla v paměti.
    /// </para>
    /// <para>
    /// Je to <c>struct</c> předávaný přes <c>ref</c>, aby výpočet hashe
    /// nealokoval paměť (hash se počítá často – každý krok při kontrole desyncu).
    /// </para>
    /// </remarks>
    public struct StateHasher
    {
        /// <summary>Počáteční hodnota FNV-1a pro 64 bitů (dáno specifikací).</summary>
        private const ulong OffsetBasis = 14695981039346656037UL;

        /// <summary>Prvočíslo FNV pro 64 bitů (dáno specifikací): 2^40 + 2^8 + 0xB3.</summary>
        private const ulong Prime = 1099511628211UL;

        /// <summary>Počet bajtů v 64bitovém čísle.</summary>
        private const int BytesInULong = 8;

        /// <summary>Počet bitů v bajtu.</summary>
        private const int BitsInByte = 8;

        /// <summary>Maska nejnižšího bajtu.</summary>
        private const ulong ByteMask = 0xFF;

        private ulong value;
        private bool started;

        /// <summary>
        /// Aktuální hodnota hashe. U nového (prázdného) hasheru je to
        /// počáteční hodnota FNV-1a.
        /// </summary>
        public ulong Value => started ? value : OffsetBasis;

        /// <summary>
        /// Přidá jeden bajt – základní krok FNV-1a: XOR bajtu, pak násobení prvočíslem.
        /// </summary>
        public void AddByte(byte data)
        {
            // `default(StateHasher)` má value = 0; počáteční hodnotu nastavíme
            // líně při prvním vstupu, aby fungoval i hasher vytvořený přes `new()`.
            if (!started)
            {
                value = OffsetBasis;
                started = true;
            }

            value ^= data;

            // Přetečení násobení je součástí algoritmu (modulo 2^64).
            value = unchecked(value * Prime);
        }

        /// <summary>Přidá 64bitové číslo bez znaménka (8 bajtů, little-endian).</summary>
        public void Add(ulong data)
        {
            for (int i = 0; i < BytesInULong; i++)
            {
                AddByte((byte)((data >> (i * BitsInByte)) & ByteMask));
            }
        }

        /// <summary>Přidá 64bitové číslo se znaménkem (jeho bitovou podobu).</summary>
        public void Add(long data) => Add(unchecked((ulong)data));

        /// <summary>
        /// Přidá 32bitové číslo. Rozšíří se na 64 bitů, takže <c>Add(5)</c>
        /// a <c>Add(5L)</c> dají stejný hash – pořadí a počet polí ve stavu
        /// je ale pevné, takže to nevadí.
        /// </summary>
        public void Add(int data) => Add((long)data);

        /// <summary>Přidá logickou hodnotu (1 / 0).</summary>
        public void Add(bool data) => Add(data ? 1UL : 0UL);

        /// <summary>Přidá číslo <see cref="Fix"/> (jeho surovou hodnotu).</summary>
        public void Add(Fix data) => Add(data.Raw);

        /// <summary>Přidá vektor (nejdřív X, pak Y).</summary>
        public void Add(FixVec2 data)
        {
            Add(data.X);
            Add(data.Y);
        }

        /// <summary>
        /// Přidá text: nejdřív délku, pak každý znak (kód UTF-16) zvlášť.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: NIKDY ne <c>text.GetHashCode()</c> – v .NET je pro
        /// řetězce náhodně solený při každém spuštění programu, takže by dva
        /// počítače (i dvě spuštění na jednom) daly různý hash.
        /// Délka na začátku zajistí jednoznačnost: „ab“ + „c“ ≠ „a“ + „bc“.
        /// </remarks>
        public void Add(string text)
        {
            Add(text.Length);
            foreach (char c in text)
            {
                Add((int)c);
            }
        }

        /// <summary>Přidá ID entity.</summary>
        public void Add(EntityId data) => Add(data.Value);
    }
}
