using System;
using Rts.Sim.Core;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy čísla s pevnou desetinnou čárkou <see cref="Fix"/>.
    /// Fix je základ veškeré matematiky simulace – chyba tady by se projevila
    /// všude (pohyb, souboj, dosahy), proto jsou testy podrobné včetně okrajů.
    /// </summary>
    public class FixTests
    {
        /// <summary>Souřadnice pravého/horního okraje mapy 256×256 ve Fix.</summary>
        private static readonly Fix MapSize = Fix.FromInt(256);

        // ------------------------------------------------------------------
        // Převody
        // ------------------------------------------------------------------

        /// <summary>
        /// Ověřuje škálu 1024 z CLAUDE.md: 1 dlaždice = 1024 surových jednotek.
        /// Kdyby se škála změnila, rozbily by se uložené replaye a data.
        /// </summary>
        [Fact]
        public void Constants_UseScale1024()
        {
            Assert.Equal(1024, Fix.Scale);
            Assert.Equal(1024, Fix.One.Raw);
            Assert.Equal(512, Fix.Half.Raw);
            Assert.Equal(1, Fix.Epsilon.Raw);
            Assert.Equal(0, Fix.Zero.Raw);
        }

        /// <summary>
        /// FromInt násobí škálou, i pro záporná čísla a krajní hodnoty int
        /// (do long se vejdou vždy, přetečení nehrozí).
        /// </summary>
        [Theory]
        [InlineData(0, 0L)]
        [InlineData(1, 1024L)]
        [InlineData(-3, -3072L)]
        [InlineData(256, 262144L)]
        [InlineData(int.MaxValue, (long)int.MaxValue * 1024)]
        [InlineData(int.MinValue, (long)int.MinValue * 1024)]
        public void FromInt_MultipliesByScale(int value, long expectedRaw)
        {
            Assert.Equal(expectedRaw, Fix.FromInt(value).Raw);
        }

        /// <summary>
        /// FromFraction umožní zadat desetinné hodnoty bez float (např. z dat)
        /// a zaokrouhluje k nule – symetricky pro kladná i záporná čísla.
        /// </summary>
        [Theory]
        [InlineData(3, 2, 1536L)]      // 1,5
        [InlineData(1, 3, 341L)]       // 0,333… → useknuto
        [InlineData(-1, 3, -341L)]     // k nule, ne k −∞ (to by bylo −342)
        [InlineData(3, 10, 307L)]      // 0,3 dlaždice za krok
        public void FromFraction_TruncatesTowardZero(long numerator, long denominator, long expectedRaw)
        {
            Assert.Equal(expectedRaw, Fix.FromFraction(numerator, denominator).Raw);
        }

        /// <summary>
        /// Rozdíl tří způsobů převodu na int – typická past: pro záporná čísla
        /// se floor a useknutí liší. Index dlaždice potřebuje floor.
        /// </summary>
        [Theory]
        [InlineData(1740L, 1, 1, 2)]      //  1,70
        [InlineData(-1740L, -2, -1, -2)]  // −1,70
        [InlineData(-512L, -1, 0, 0)]     // −0,50: floor −1, useknutí 0, zaokrouhlení nahoru 0
        [InlineData(512L, 0, 0, 1)]       //  0,50
        [InlineData(-1536L, -2, -1, -1)]  // −1,50: polovina se zaokrouhlí k +∞
        [InlineData(-1, -1, 0, 0)]        // nejmenší záporné číslo leží v dlaždici −1
        public void IntConversions_DifferForNegativeNumbers(long raw, int floor, int truncated, int rounded)
        {
            Fix value = Fix.FromRaw(raw);
            Assert.Equal(floor, value.FloorToInt());
            Assert.Equal(truncated, value.ToIntTruncated());
            Assert.Equal(rounded, value.RoundToInt());
        }

        /// <summary>
        /// Okraje mapy: souřadnice 256,0 a těsně pod ní se převedou na správné
        /// indexy dlaždic (256 = už mimo mapu, 255,999 = poslední dlaždice).
        /// </summary>
        [Fact]
        public void FloorToInt_AtMapEdge()
        {
            Assert.Equal(256, MapSize.FloorToInt());
            Assert.Equal(255, (MapSize - Fix.Epsilon).FloorToInt());
            Assert.Equal(0, Fix.Zero.FloorToInt());
            Assert.Equal(-1, (Fix.Zero - Fix.Epsilon).FloorToInt());
        }

        // ------------------------------------------------------------------
        // Aritmetika
        // ------------------------------------------------------------------

        /// <summary>Základní aritmetika dává očekávané výsledky.</summary>
        [Fact]
        public void Arithmetic_BasicOperations()
        {
            Fix twoAndHalf = Fix.FromFraction(5, 2);
            Fix four = Fix.FromInt(4);

            Assert.Equal(Fix.FromFraction(13, 2), twoAndHalf + four);
            Assert.Equal(Fix.FromFraction(-3, 2), twoAndHalf - four);
            Assert.Equal(Fix.FromInt(10), twoAndHalf * four);
            Assert.Equal(Fix.FromFraction(5, 8), twoAndHalf / four);
            Assert.Equal(Fix.FromFraction(1, 4), Fix.Half * Fix.Half);
            Assert.Equal(Fix.FromFraction(-5, 2), -twoAndHalf);
            Assert.Equal(Fix.FromInt(10), twoAndHalf * 4);
            Assert.Equal(Fix.FromInt(10), 4 * twoAndHalf);
            Assert.Equal(Fix.FromFraction(5, 8), twoAndHalf / 4);
        }

        /// <summary>
        /// Násobení zaokrouhluje k nule, takže (−a)·b == −(a·b) i u výsledků
        /// s „useknutým“ zbytkem. S posunem bitů (zaokrouhlení k −∞) by to neplatilo
        /// a zrcadlově otočené situace v simulaci by se chovaly mírně jinak.
        /// </summary>
        [Theory]
        [InlineData(3L, 512L)]       // 3/1024 · 0,5 = 1,5/1024 → 1
        [InlineData(1L, 1L)]         // 1/1024 · 1/1024 → 0
        [InlineData(1023L, 1023L)]
        [InlineData(262143L, 7L)]
        public void Multiply_IsSymmetricUnderNegation(long aRaw, long bRaw)
        {
            Fix a = Fix.FromRaw(aRaw);
            Fix b = Fix.FromRaw(bRaw);

            Assert.Equal(-(a * b), (-a) * b);
            Assert.Equal(-(a * b), a * (-b));
            Assert.Equal(a * b, (-a) * (-b));
        }

        /// <summary>
        /// Konkrétní případ zaokrouhlení k nule: −1,5/1024 → −1/1024 (ne −2/1024).
        /// </summary>
        [Fact]
        public void Multiply_RoundsTowardZero()
        {
            Assert.Equal(1, (Fix.FromRaw(3) * Fix.Half).Raw);
            Assert.Equal(-1, (Fix.FromRaw(-3) * Fix.Half).Raw);
            Assert.Equal(0, (Fix.Epsilon * Fix.Epsilon).Raw);
        }

        /// <summary>
        /// Dělení: zachová desetinnou část, zaokrouhluje k nule, nulou nedělí.
        /// </summary>
        [Fact]
        public void Divide_KeepsFractionAndRoundsTowardZero()
        {
            Assert.Equal(341, (Fix.One / Fix.FromInt(3)).Raw);
            Assert.Equal(-341, (-Fix.One / Fix.FromInt(3)).Raw);
            Assert.Equal(-341, (Fix.One / Fix.FromInt(-3)).Raw);
            Assert.Throws<DivideByZeroException>(() => Fix.One / Fix.Zero);
            Assert.Throws<DivideByZeroException>(() => Fix.One / 0);
        }

        // ------------------------------------------------------------------
        // Přetečení – rozsah mapy 256×256 musí být bezpečný, mimo něj výjimka
        // ------------------------------------------------------------------

        /// <summary>
        /// Nejhorší součiny v rozsahu mapy: souřadnice · souřadnice (256 · 256)
        /// a plocha celé mapy na druhou ještě nepřetečou a jsou přesné.
        /// To je záruka z CLAUDE.md, na které bude stavět celý pohyb a souboj.
        /// </summary>
        [Fact]
        public void Multiply_WithinMapRange_DoesNotOverflow()
        {
            Assert.Equal(Fix.FromInt(65536), MapSize * MapSize);
            Assert.Equal(Fix.FromInt(-65536), -MapSize * MapSize);

            // Dvojnásobek mapy (rozdíl souřadnic −256 … +256) na druhou.
            Fix doubleMap = MapSize * 2;
            Assert.Equal(Fix.FromInt(262144), doubleMap * doubleMap);

            // I plocha mapy na druhou (65536²) se vejde – rezerva je řádově obrovská.
            Fix area = MapSize * MapSize;
            Assert.Equal(Fix.FromInt(65536) * 65536, area * area);
        }

        /// <summary>
        /// Přetečení mimo rozsah musí vyhodit výjimku (checked aritmetika),
        /// ne potichu vrátit nesmyslné „přetočené“ číslo. Tichá chyba by se
        /// projevila až jako nevysvětlitelné chování jednotek.
        /// </summary>
        [Fact]
        public void Overflow_ThrowsInsteadOfWrapping()
        {
            Fix big = Fix.FromInt(int.MaxValue);

            Assert.Throws<OverflowException>(() => big * big);
            Assert.Throws<OverflowException>(() => Fix.MaxValue + Fix.Epsilon);
            Assert.Throws<OverflowException>(() => Fix.MinValue - Fix.Epsilon);
            Assert.Throws<OverflowException>(() => -Fix.MinValue);
            Assert.Throws<OverflowException>(() => Fix.Abs(Fix.MinValue));
            Assert.Throws<OverflowException>(() => Fix.MaxValue * 2);
            Assert.Throws<OverflowException>(() => Fix.MaxValue / Fix.One);
            Assert.Throws<OverflowException>(() => Fix.MaxValue.FloorToInt());
        }

        // ------------------------------------------------------------------
        // Porovnání a pomocné funkce
        // ------------------------------------------------------------------

        /// <summary>Porovnávací operátory, Equals, CompareTo a hash jsou konzistentní.</summary>
        [Fact]
        public void Comparison_IsConsistent()
        {
            Fix a = Fix.FromInt(1);
            Fix b = Fix.FromInt(2);

            Assert.True(a < b);
            Assert.True(a <= b);
            Assert.True(b > a);
            Assert.True(b >= a);
            Assert.True(a != b);
            Assert.True(a == Fix.FromRaw(1024));
            Assert.True(a.Equals(Fix.FromRaw(1024)));
            Assert.True(a.Equals((object)Fix.FromRaw(1024)));
            Assert.False(a.Equals((object)1024L));
            Assert.Equal(a.GetHashCode(), Fix.FromRaw(1024).GetHashCode());
            Assert.True(a.CompareTo(b) < 0);
            Assert.True(b.CompareTo(a) > 0);
            Assert.Equal(0, a.CompareTo(Fix.One));
        }

        /// <summary>Abs, Min, Max a Clamp.</summary>
        [Fact]
        public void Helpers_AbsMinMaxClamp()
        {
            Fix minus = Fix.FromInt(-5);
            Fix plus = Fix.FromInt(5);

            Assert.Equal(plus, Fix.Abs(minus));
            Assert.Equal(plus, Fix.Abs(plus));
            Assert.Equal(minus, Fix.Min(minus, plus));
            Assert.Equal(plus, Fix.Max(minus, plus));
            Assert.Equal(Fix.Zero, Fix.Clamp(Fix.Zero, minus, plus));
            Assert.Equal(plus, Fix.Clamp(Fix.FromInt(9), minus, plus));
            Assert.Equal(minus, Fix.Clamp(Fix.FromInt(-9), minus, plus));
            Assert.Throws<ArgumentException>(() => Fix.Clamp(Fix.Zero, plus, minus));
        }

        /// <summary>
        /// Výpis pro ladění (bez double): tři useknutá desetinná místa,
        /// nezávisle na jazyku systému (tečka, ne čárka) a funkční i pro MinValue.
        /// </summary>
        [Theory]
        [InlineData(1536L, "1.500")]
        [InlineData(-1536L, "-1.500")]
        [InlineData(0L, "0.000")]
        [InlineData(1L, "0.000")]
        [InlineData(-1L, "-0.000")]
        [InlineData(262144L, "256.000")]
        [InlineData(341L, "0.333")]
        [InlineData(long.MinValue, "-9007199254740992.000")]
        public void ToString_FormatsWithoutFloat(long raw, string expected)
        {
            Assert.Equal(expected, Fix.FromRaw(raw).ToString());
        }

        // ------------------------------------------------------------------
        // Odmocnina
        // ------------------------------------------------------------------

        /// <summary>
        /// Celočíselná odmocnina na okrajích: 0, malá čísla, druhé mocniny
        /// a jejich sousedé, maximum ulong.
        /// </summary>
        [Theory]
        [InlineData(0UL, 0UL)]
        [InlineData(1UL, 1UL)]
        [InlineData(2UL, 1UL)]
        [InlineData(3UL, 1UL)]
        [InlineData(4UL, 2UL)]
        [InlineData(15UL, 3UL)]
        [InlineData(16UL, 4UL)]
        [InlineData(17UL, 4UL)]
        [InlineData(18446744065119617025UL, 4294967295UL)]  // (2^32 − 1)²
        [InlineData(18446744065119617024UL, 4294967294UL)]  // (2^32 − 1)² − 1
        [InlineData(ulong.MaxValue, 4294967295UL)]
        public void IntegerSqrt_EdgeCases(ulong value, ulong expected)
        {
            Assert.Equal(expected, Fix.IntegerSqrt(value));
        }

        /// <summary>
        /// Definice celočíselné odmocniny r = ⌊√v⌋ ⇔ r² ≤ v &lt; (r+1)²,
        /// ověřená na všech číslech 0 … 100 000 a na pseudonáhodných velkých
        /// číslech napříč celým rozsahem ulong. (UInt128 brání přetečení v testu.)
        /// </summary>
        [Fact]
        public void IntegerSqrt_SatisfiesDefinition()
        {
            for (ulong v = 0; v <= 100_000; v++)
            {
                AssertIsFloorSqrt(v, Fix.IntegerSqrt(v));
            }

            // Jednoduchý LCG s pevným seedem – test je tak sám deterministický.
            ulong state = 0x9E3779B97F4A7C15UL;
            for (int i = 0; i < 10_000; i++)
            {
                state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
                AssertIsFloorSqrt(state, Fix.IntegerSqrt(state));
            }
        }

        /// <summary>
        /// Fix.Sqrt: přesné výsledky pro druhé mocniny (včetně 256² = plocha mapy),
        /// odmocnina z 2 s přesností na 1/1024 a z čísel menších než 1.
        /// </summary>
        [Theory]
        [InlineData(0L, 0L)]
        [InlineData(1024L, 1024L)]           // √1 = 1
        [InlineData(4096L, 2048L)]           // √4 = 2
        [InlineData(256L, 512L)]             // √0,25 = 0,5
        [InlineData(2048L, 1448L)]           // √2 = 1,41406… (skutečně 1,41421)
        [InlineData(67108864L, 262144L)]     // √65536 = 256
        [InlineData(1L, 32L)]                // √(1/1024) = 1/32
        public void Sqrt_KnownValues(long raw, long expectedRaw)
        {
            Assert.Equal(expectedRaw, Fix.Sqrt(Fix.FromRaw(raw)).Raw);
        }

        /// <summary>
        /// Odmocnina je neklesající – větší vstup nikdy nedá menší výsledek.
        /// Porušení by způsobilo např. že vzdálenější cíl vypadá blíž.
        /// </summary>
        [Fact]
        public void Sqrt_IsMonotonic()
        {
            long previous = 0;
            for (long raw = 0; raw <= 300_000; raw++)
            {
                long current = Fix.Sqrt(Fix.FromRaw(raw)).Raw;
                Assert.True(current >= previous, $"Sqrt není monotónní u raw={raw}");
                previous = current;
            }
        }

        /// <summary>
        /// Záporný vstup je chyba programu → výjimka. Příliš velký vstup
        /// (nad MaxSqrtRaw) by přetekl při násobení škálou → výjimka;
        /// samotné MaxSqrtRaw ještě projde.
        /// </summary>
        [Fact]
        public void Sqrt_InvalidInputs_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Fix.Sqrt(-Fix.Epsilon));
            Assert.Throws<OverflowException>(() => Fix.Sqrt(Fix.FromRaw(Fix.MaxSqrtRaw + 1)));
            Assert.Throws<OverflowException>(() => Fix.Sqrt(Fix.MaxValue));

            Fix maxRoot = Fix.Sqrt(Fix.FromRaw(Fix.MaxSqrtRaw));
            Assert.True(maxRoot > Fix.Zero);
        }

        /// <summary>Pomocná kontrola: r = ⌊√v⌋.</summary>
        private static void AssertIsFloorSqrt(ulong value, ulong root)
        {
            UInt128 v = value;
            UInt128 r = root;
            Assert.True(r * r <= v, $"IntegerSqrt({value}) = {root} je moc velké");
            Assert.True((r + 1) * (r + 1) > v, $"IntegerSqrt({value}) = {root} je moc malé");
        }
    }
}
