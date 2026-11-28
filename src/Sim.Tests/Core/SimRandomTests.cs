using System;
using Rts.Sim.Core;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy deterministického generátoru náhody <see cref="SimRandom"/>.
    /// </summary>
    public class SimRandomTests
    {
        /// <summary>Kolik čísel se v testech posloupností porovnává.</summary>
        private const int SequenceLength = 1000;

        /// <summary>
        /// Stejný seed = stejná posloupnost. Základ determinismu: kdyby to neplatilo,
        /// každý počítač by „házel kostkou“ jinak.
        /// </summary>
        [Fact]
        public void SameSeed_ProducesSameSequence()
        {
            SimRandom a = SimRandom.FromSeed(42);
            SimRandom b = SimRandom.FromSeed(42);

            for (int i = 0; i < SequenceLength; i++)
            {
                Assert.Equal(a.NextULong(), b.NextULong());
            }
        }

        /// <summary>
        /// Sousední seedy dají hned od prvního čísla různé posloupnosti
        /// (díky promíchání seedu přes SplitMix64).
        /// </summary>
        [Fact]
        public void DifferentSeeds_ProduceDifferentSequences()
        {
            Assert.NotEqual(SimRandom.FromSeed(1).NextULong(), SimRandom.FromSeed(2).NextULong());
        }

        /// <summary>
        /// SplitMix64 odpovídá referenční implementaci (S. Vigna): pro vstup 0
        /// je výstup 0xE220A8397B1DCDAF. Ověřuje algoritmus proti nezávislé hodnotě,
        /// ne jen proti sobě samému – chybná konstanta by jinak prošla.
        /// </summary>
        [Fact]
        public void SplitMix64_MatchesReferenceValue()
        {
            Assert.Equal(0xE220A8397B1DCDAFUL, SimRandom.SplitMix64(0));
        }

        /// <summary>
        /// Seed 0 je platný a stav generátoru nikdy není 0 (xorshift by z nuly
        /// generoval už jen nuly).
        /// </summary>
        [Fact]
        public void SeedZero_IsValidAndStateIsNonZero()
        {
            SimRandom random = SimRandom.FromSeed(0);
            for (int i = 0; i < SequenceLength; i++)
            {
                random.NextULong();
                Assert.NotEqual(0UL, random.State);
            }
        }

        /// <summary>
        /// Generátor obnovený z uloženého stavu pokračuje stejnou posloupností.
        /// Nutné pro snapshot (uložení hry) – stav RNG je součástí stavu simulace.
        /// </summary>
        [Fact]
        public void FromState_ContinuesSameSequence()
        {
            SimRandom original = SimRandom.FromSeed(123);
            original.NextULong();
            original.NextULong();

            SimRandom restored = SimRandom.FromState(original.State);
            for (int i = 0; i < SequenceLength; i++)
            {
                Assert.Equal(original.NextULong(), restored.NextULong());
            }
        }

        /// <summary>Stav 0 se nedá obnovit – je pro xorshift neplatný.</summary>
        [Fact]
        public void FromState_RejectsZero()
        {
            Assert.Throws<ArgumentException>(() => SimRandom.FromState(0));
        }

        /// <summary>
        /// NextInt vrací jen hodnoty v intervalu a pokryje všechny – hrubá
        /// kontrola rovnoměrnosti (každá hodnota z 0–9 padne zhruba 10 %).
        /// </summary>
        [Fact]
        public void NextInt_StaysInRangeAndCoversAllValues()
        {
            const int Bound = 10;
            const int Samples = 100_000;

            // Tolerance ±10 % od očekávaného počtu – výrazně víc, než dovolí náhoda.
            const int Expected = Samples / Bound;
            const int Tolerance = Expected / 10;

            SimRandom random = SimRandom.FromSeed(7);
            int[] counts = new int[Bound];

            for (int i = 0; i < Samples; i++)
            {
                int value = random.NextInt(Bound);
                Assert.InRange(value, 0, Bound - 1);
                counts[value]++;
            }

            foreach (int count in counts)
            {
                Assert.InRange(count, Expected - Tolerance, Expected + Tolerance);
            }
        }

        /// <summary>Varianta s dolní mezí: výsledky jsou v ⟨min; max), včetně záporných.</summary>
        [Fact]
        public void NextIntWithMin_StaysInRange()
        {
            SimRandom random = SimRandom.FromSeed(9);
            for (int i = 0; i < SequenceLength; i++)
            {
                Assert.InRange(random.NextInt(-5, 5), -5, 4);
            }
        }

        /// <summary>Prázdný nebo záporný interval je chyba volajícího.</summary>
        [Fact]
        public void NextInt_RejectsInvalidBounds()
        {
            SimRandom random = SimRandom.FromSeed(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(5, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(int.MinValue, int.MaxValue));
        }
    }
}
