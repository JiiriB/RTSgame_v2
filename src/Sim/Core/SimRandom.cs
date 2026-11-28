using System;

namespace Rts.Sim.Core
{
    /// <summary>
    /// Deterministický generátor pseudonáhodných čísel (PRNG) simulace.
    /// Jediný povolený zdroj náhody v <c>src/Sim</c> (CLAUDE.md, sekce 1).
    /// Stejný seed = na každém počítači stejná posloupnost čísel.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Algoritmus: <b>xorshift64*</b> (Marsaglia / Vigna). Stav je jediné 64bitové
    /// číslo; každý krok ho „promíchá“ třemi posuny a XORy (xorshift) a výstup
    /// se ještě vynásobí lichou konstantou (*), což zlepší kvalitu nižších bitů.
    /// Perioda je 2^64 − 1, stav nesmí být nikdy 0 (z nuly by vycházely jen nuly).
    /// </para>
    /// <para>
    /// Proč ne <c>System.Random</c>: jeho vnitřní algoritmus není součástí
    /// specifikace a mezi verzemi .NET se už změnil. Navíc jeho stav nejde
    /// vyčíst a uložit do snapshotu. Tady je stav jedno číslo <see cref="State"/>.
    /// </para>
    /// <para>
    /// Seed se nepoužije přímo jako stav, ale projde funkcí <see cref="SplitMix64"/>.
    /// Podobné seedy (1, 2, 3…) by jinak daly na začátku podobné posloupnosti
    /// a seed 0 by byl neplatný.
    /// </para>
    /// </remarks>
    public sealed class SimRandom
    {
        /// <summary>Násobicí konstanta výstupu xorshift64* (z publikace S. Vigny).</summary>
        private const ulong OutputMultiplier = 0x2545F4914F6CDD1DUL;

        /// <summary>
        /// Náhradní stav pro jediný seed, ze kterého by SplitMix64 vyrobil nulu.
        /// Libovolné nenulové číslo (zde zlatý řez · 2^64).
        /// </summary>
        private const ulong FallbackState = 0x9E3779B97F4A7C15UL;

        /// <summary>
        /// Aktuální vnitřní stav. Patří do stavu simulace: ukládá se do snapshotu
        /// a započítává do hashe. Vždy nenulový.
        /// </summary>
        public ulong State { get; private set; }

        private SimRandom(ulong state)
        {
            State = state;
        }

        /// <summary>
        /// Vytvoří generátor ze seedu zápasu. Libovolný seed (i 0) je platný.
        /// </summary>
        public static SimRandom FromSeed(ulong seed)
        {
            ulong state = SplitMix64(seed);
            return new SimRandom(state != 0 ? state : FallbackState);
        }

        /// <summary>
        /// Obnoví generátor z uloženého stavu (načtení snapshotu). Pokračuje
        /// přesně tam, kde původní generátor skončil.
        /// </summary>
        /// <exception cref="ArgumentException">Pro stav 0, který je neplatný.</exception>
        public static SimRandom FromState(ulong state)
        {
            if (state == 0)
            {
                throw new ArgumentException("Stav SimRandom nesmí být 0.", nameof(state));
            }

            return new SimRandom(state);
        }

        /// <summary>
        /// Jeden krok funkce SplitMix64: z libovolného 64bitového čísla udělá
        /// dobře promíchané číslo. Je to bijekce (různé vstupy → různé výstupy).
        /// </summary>
        /// <remarks>
        /// Princip: přičte se „zlatý“ krok a výsledek se dvakrát promíchá
        /// (XOR s posunutou kopií + násobení lichou konstantou). Každý vstupní bit
        /// tak ovlivní zhruba polovinu výstupních bitů (tzv. lavinový efekt).
        /// </remarks>
        public static ulong SplitMix64(ulong value)
        {
            // DETERMINISMUS: násobení a sčítání ulong „přetéká“ modulo 2^64 – to je
            // zde žádoucí a v C# přesně definované (výchozí kontext je unchecked).
            ulong z = unchecked(value + 0x9E3779B97F4A7C15UL);
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            return z ^ (z >> 31);
        }

        /// <summary>
        /// Vrátí další pseudonáhodné 64bitové číslo (celý rozsah <c>ulong</c>).
        /// </summary>
        public ulong NextULong()
        {
            ulong x = State;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            State = x;
            return unchecked(x * OutputMultiplier);
        }

        /// <summary>
        /// Vrátí rovnoměrně rozdělené celé číslo z intervalu ⟨0; <paramref name="maxExclusive"/>).
        /// </summary>
        /// <remarks>
        /// Proč ne prostě <c>NextULong() % max</c>: 2^64 obecně není dělitelné
        /// <c>max</c>, takže nízká čísla by padala o chlup častěji (modulo bias).
        /// Řešení „odmítnutím“ (rejection sampling): spodních <c>2^64 mod max</c>
        /// hodnot zahodíme a losujeme znovu. Zbylý rozsah je přesným násobkem
        /// <c>max</c>, takže každý výsledek má stejnou šanci. Opakování nastává
        /// extrémně vzácně, a protože závisí jen na stavu generátoru,
        /// je i počet opakování deterministický.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">Když <paramref name="maxExclusive"/> ≤ 0.</exception>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "Horní mez musí být kladná.");
            }

            ulong bound = (ulong)maxExclusive;

            // (2^64 − bound) mod bound == 2^64 mod bound, spočítané bez přetečení.
            ulong threshold = unchecked(0UL - bound) % bound;

            while (true)
            {
                ulong value = NextULong();
                if (value >= threshold)
                {
                    return (int)(value % bound);
                }
            }
        }

        /// <summary>
        /// Vrátí rovnoměrně rozdělené celé číslo z intervalu
        /// ⟨<paramref name="minInclusive"/>; <paramref name="maxExclusive"/>).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Když interval je prázdný.</exception>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "Prázdný interval.");
            }

            // Rozdíl počítáme v long – u extrémních mezí by se do int nevešel.
            long range = (long)maxExclusive - minInclusive;
            if (range > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "Interval je příliš široký.");
            }

            return minInclusive + NextInt((int)range);
        }
    }
}
