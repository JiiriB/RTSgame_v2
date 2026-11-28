using System;
using Rts.Sim.Core;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy 2D vektoru <see cref="FixVec2"/>: délka, normalizace, vzdálenost
    /// a chování na okrajích mapy 256×256.
    /// </summary>
    public class FixVec2Tests
    {
        /// <summary>Velikost mapy v dlaždicích (CLAUDE.md, sekce 4).</summary>
        private const int MapTiles = 256;

        /// <summary>
        /// Povolená odchylka délky normalizovaného vektoru od 1 v surových jednotkách
        /// (3/1024 ≈ 0,3 %). Každá složka se zaokrouhlí k nule (chyba &lt; 1)
        /// a délka je zaokrouhlená dolů, dohromady tedy nejvýš pár jednotek.
        /// </summary>
        private const long NormalizeToleranceRaw = 3;

        /// <summary>Základní operace s vektory po složkách.</summary>
        [Fact]
        public void Arithmetic_WorksPerComponent()
        {
            FixVec2 a = FixVec2.FromInt(1, 2);
            FixVec2 b = FixVec2.FromInt(3, -4);

            Assert.Equal(FixVec2.FromInt(4, -2), a + b);
            Assert.Equal(FixVec2.FromInt(-2, 6), a - b);
            Assert.Equal(FixVec2.FromInt(-1, -2), -a);
            Assert.Equal(FixVec2.FromInt(3, 6), a * Fix.FromInt(3));
            Assert.Equal(FixVec2.FromInt(3, 6), Fix.FromInt(3) * a);
            Assert.Equal(FixVec2.FromInt(3, 6), a * 3);
            Assert.Equal(new FixVec2(Fix.Half, Fix.One), a / Fix.FromInt(2));
            Assert.True(a != b);
            Assert.True(a == FixVec2.FromInt(1, 2));
            Assert.True(a.Equals((object)FixVec2.FromInt(1, 2)));
            Assert.Equal(a.GetHashCode(), FixVec2.FromInt(1, 2).GetHashCode());
            Assert.Equal("(1.000, 2.000)", a.ToString());
        }

        /// <summary>
        /// Skalární a vektorový součin – znaménka odpovídají geometrickému významu.
        /// </summary>
        [Fact]
        public void DotAndCross_HaveExpectedSigns()
        {
            Assert.Equal(Fix.Zero, FixVec2.Dot(FixVec2.UnitX, FixVec2.UnitY));          // kolmé
            Assert.Equal(Fix.One, FixVec2.Dot(FixVec2.UnitX, FixVec2.UnitX));
            Assert.Equal(-Fix.One, FixVec2.Dot(FixVec2.UnitX, -FixVec2.UnitX));        // proti sobě
            Assert.Equal(Fix.FromInt(11), FixVec2.Dot(FixVec2.FromInt(1, 2), FixVec2.FromInt(3, 4)));

            Assert.Equal(Fix.One, FixVec2.Cross(FixVec2.UnitX, FixVec2.UnitY));        // proti směru hodinek
            Assert.Equal(-Fix.One, FixVec2.Cross(FixVec2.UnitY, FixVec2.UnitX));       // po směru
        }

        /// <summary>
        /// Pythagorejské trojice dávají přesnou délku – ověřuje, že délka se
        /// počítá ze surových hodnot bez zbytečné ztráty přesnosti.
        /// </summary>
        [Theory]
        [InlineData(3, 4, 5)]
        [InlineData(-3, 4, 5)]
        [InlineData(5, -12, 13)]
        [InlineData(0, -7, 7)]
        [InlineData(0, 0, 0)]
        public void Length_ExactForPythagoreanTriples(int x, int y, int expected)
        {
            FixVec2 v = FixVec2.FromInt(x, y);
            Assert.Equal(Fix.FromInt(expected), v.Length());
            Assert.Equal(Fix.FromInt(expected * expected), v.LengthSquared());
        }

        /// <summary>
        /// Nejkratší možný nenulový vektor (1/1024, 1/1024) má nenulovou délku.
        /// Při výpočtu přes LengthSquared → Sqrt by vyšla 0 (ztráta přesnosti).
        /// </summary>
        [Fact]
        public void Length_OfTinyVector_IsNotZero()
        {
            FixVec2 tiny = new FixVec2(Fix.Epsilon, Fix.Epsilon);
            Assert.Equal(1, tiny.Length().Raw);  // ⌊√2⌋ = 1
        }

        /// <summary>
        /// Vzdálenost přes celou úhlopříčku mapy 256×256 = 256·√2 ≈ 362,039.
        /// Surově ⌊√(2 · 262144²)⌋ = 370727. Ověřuje přesnost i to, že největší
        /// vzdálenost na mapě bezpečně nepřeteče.
        /// </summary>
        [Fact]
        public void Distance_AcrossMapDiagonal_IsExact()
        {
            FixVec2 corner0 = FixVec2.Zero;
            FixVec2 corner1 = FixVec2.FromInt(MapTiles, MapTiles);

            Assert.Equal(370727, FixVec2.Distance(corner0, corner1).Raw);
            Assert.Equal(FixVec2.Distance(corner0, corner1), FixVec2.Distance(corner1, corner0));

            // 256² + 256² = 131072 dlaždic²
            Assert.Equal(Fix.FromInt(2 * MapTiles * MapTiles), FixVec2.DistanceSquared(corner0, corner1));
        }

        /// <summary>
        /// Okrajový případ: body mimo mapu (např. při výpočtu odpuzování
        /// může vzniknout dočasná záporná pozice) – rozdíl −256 … +256
        /// po obou osách. Ani dvojnásobek mapy nepřeteče a výsledek je ⌊√⌋.
        /// </summary>
        [Fact]
        public void Distance_DoubleMapRange_DoesNotOverflow()
        {
            FixVec2 a = FixVec2.FromInt(-MapTiles, -MapTiles);
            FixVec2 b = FixVec2.FromInt(MapTiles, MapTiles);

            long raw = FixVec2.Distance(a, b).Raw;
            long diffRaw = 2L * MapTiles * Fix.Scale;
            long squared = 2 * diffRaw * diffRaw;

            Assert.True(raw * raw <= squared);
            Assert.True((raw + 1) * (raw + 1) > squared);
        }

        /// <summary>
        /// Za hranicí MaxSafeComponentRaw musí výpočet délky vyhodit výjimku
        /// (ne vrátit nesmysl). Na hranici samotné ještě projde.
        /// </summary>
        [Fact]
        public void Length_BeyondSafeRange_Throws()
        {
            Fix safe = Fix.FromRaw(FixVec2.MaxSafeComponentRaw);
            FixVec2 atLimit = new FixVec2(safe, -safe);
            Assert.True(atLimit.Length() > Fix.Zero);

            Fix unsafeValue = Fix.FromRaw(1L << 32);
            FixVec2 tooBig = new FixVec2(unsafeValue, unsafeValue);
            Assert.Throws<OverflowException>(() => tooBig.Length());
            Assert.Throws<OverflowException>(() => tooBig.Normalized());
        }

        /// <summary>
        /// Normalizovaný vektor má délku 1 (v toleranci) pro všech 1024 směrů
        /// a pro různé velikosti – od nejmenších (pár surových jednotek)
        /// po úhlopříčku mapy. Tím se ověří i zvýšení přesnosti u krátkých vektorů.
        /// </summary>
        [Fact]
        public void Normalized_HasUnitLength_ForAllDirectionsAndSizes()
        {
            for (int angle = 0; angle < FixMath.FullTurn; angle++)
            {
                FixVec2 direction = FixVec2.FromAngle(angle);

                FixVec2[] samples =
                {
                    new FixVec2(Fix.FromRaw(direction.X.Raw / 100), Fix.FromRaw(direction.Y.Raw / 100)), // ~0,01 dlaždice
                    direction,
                    direction * MapTiles,
                    direction * 362,                                                                     // ~úhlopříčka mapy
                };

                foreach (FixVec2 sample in samples)
                {
                    FixVec2 normalized = sample.Normalized();
                    long error = Math.Abs(normalized.Length().Raw - Fix.One.Raw);
                    Assert.True(
                        error <= NormalizeToleranceRaw,
                        $"úhel {angle}, vektor {sample}: délka po normalizaci {normalized.Length()}");
                }
            }
        }

        /// <summary>
        /// Nejkratší vektor (1/1024, 1/1024) se normalizuje na ≈ (0,707; 0,707).
        /// Bez zvýšení přesnosti by vyšlo (1; 1) s délkou 1,41.
        /// </summary>
        [Fact]
        public void Normalized_TinyVector_IsAccurate()
        {
            FixVec2 n = new FixVec2(Fix.Epsilon, Fix.Epsilon).Normalized();
            Assert.Equal(724, n.X.Raw);   // 1024 / √2 = 724,08
            Assert.Equal(724, n.Y.Raw);
        }

        /// <summary>
        /// Normalizace zachovává směr: osové vektory jsou přesné a pro opačný
        /// vektor vyjde přesně opačný výsledek (symetrie díky zaokrouhlení k nule).
        /// </summary>
        [Fact]
        public void Normalized_PreservesDirectionAndSymmetry()
        {
            Assert.Equal(FixVec2.UnitX, FixVec2.FromInt(MapTiles, 0).Normalized());
            Assert.Equal(-FixVec2.UnitY, FixVec2.FromInt(0, -5).Normalized());
            Assert.Equal(FixVec2.UnitX, new FixVec2(Fix.Epsilon, Fix.Zero).Normalized());

            FixVec2[] vectors =
            {
                FixVec2.FromInt(3, 7),
                new FixVec2(Fix.FromRaw(1), Fix.FromRaw(1000)),
                FixVec2.FromInt(MapTiles, MapTiles - 1),
                new FixVec2(Fix.FromRaw(-12345), Fix.FromRaw(678)),
            };

            foreach (FixVec2 v in vectors)
            {
                FixVec2 n = v.Normalized();
                Assert.Equal(-n, (-v).Normalized());
                Assert.Equal(Math.Sign(v.X.Raw), Math.Sign(n.X.Raw));
                Assert.Equal(Math.Sign(v.Y.Raw), Math.Sign(n.Y.Raw));
            }
        }

        /// <summary>
        /// Nulový vektor nemá směr – normalizace vrací nulu místo dělení nulou.
        /// V simulaci to nastává běžně (jednotka už stojí v cíli).
        /// </summary>
        [Fact]
        public void Normalized_ZeroVector_ReturnsZero()
        {
            Assert.Equal(FixVec2.Zero, FixVec2.Zero.Normalized());
        }

        /// <summary>
        /// Typické použití v souboji: „je cíl v dosahu?“ porovnáním druhých
        /// mocnin. Bod přesně na hranici dosahu je v dosahu, o 1/1024 dál už ne.
        /// </summary>
        [Fact]
        public void DistanceSquared_RangeCheckAtBoundary()
        {
            Fix range = Fix.FromInt(5);
            FixVec2 shooter = FixVec2.FromInt(100, 100);
            FixVec2 atRange = shooter + FixVec2.FromInt(3, 4);
            FixVec2 beyond = atRange + new FixVec2(Fix.Epsilon, Fix.Zero);

            Assert.True(FixVec2.DistanceSquared(shooter, atRange) <= range * range);
            Assert.False(FixVec2.DistanceSquared(shooter, beyond) <= range * range);
        }
    }
}
