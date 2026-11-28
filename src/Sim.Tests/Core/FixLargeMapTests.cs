using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy přetečení výpočtů <see cref="Fix"/> / <see cref="FixVec2"/>
    /// v rozích NEJVĚTŠÍ povolené mapy 1024 × 1024 (CLAUDE.md, sekce 1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Proč je to důležité: přetečení v <c>checked</c> aritmetice shodí simulaci
    /// výjimkou, v <c>unchecked</c> by tiše dalo nesmysl (záporná vzdálenost)
    /// – a obojí by se projevilo jen na velkých mapách, tedy pozdě a vzácně.
    /// Proto se kritické výpočty testují přímo na hranici rozsahu.
    /// </para>
    /// <para>
    /// Očekávané hodnoty jsou spočítané nezávisle celočíselnou odmocninou
    /// (Python <c>math.isqrt</c>), ne opsané z výsledku testovaného kódu.
    /// </para>
    /// </remarks>
    public class FixLargeMapTests
    {
        /// <summary>Strana největší mapy v dlaždicích.</summary>
        private const int MaxSide = Map.MaxSideTiles;

        /// <summary>Surová souřadnice pravého/dolního okraje: 1024 · 1024 = 2^20.</summary>
        private const long EdgeRaw = MaxSide * Fix.Scale;

        /// <summary>⌊√(2 · (2^20)²)⌋ = ⌊2^20 · √2⌋ – úhlopříčka mapy surově.</summary>
        private const long DiagonalRaw = 1_482_910;

        /// <summary>⌊√(2 · (2^21)²)⌋ – úhlopříčka přes dvojnásobný rozsah (−1024 … +1024).</summary>
        private const long DoubleDiagonalRaw = 2_965_820;

        /// <summary>Úhlopříčka od [0, 0] k poslední representovatelné pozici (1024 − 1/1024) na obou osách.</summary>
        private const long LastPointDiagonalRaw = 1_482_908;

        /// <summary>
        /// Vzdálenost a její druhá mocnina mezi protilehlými rohy mapy 1024 × 1024
        /// (obě úhlopříčky, oba směry) – přesné hodnoty, žádné přetečení.
        /// Druhá mocnina 2 · 1024² = 2 097 152 dlaždic² je surově 2^31: o jedna víc,
        /// než se vejde do <c>int</c> – proto je <c>Fix.Raw</c> typu <c>long</c>.
        /// </summary>
        [Fact]
        public void CornerToCorner_DistanceAndSquare_AreExact()
        {
            FixVec2 topLeft = FixVec2.Zero;
            FixVec2 topRight = FixVec2.FromInt(MaxSide, 0);
            FixVec2 bottomLeft = FixVec2.FromInt(0, MaxSide);
            FixVec2 bottomRight = FixVec2.FromInt(MaxSide, MaxSide);

            Assert.Equal(DiagonalRaw, FixVec2.Distance(topLeft, bottomRight).Raw);
            Assert.Equal(DiagonalRaw, FixVec2.Distance(bottomRight, topLeft).Raw);
            Assert.Equal(DiagonalRaw, FixVec2.Distance(topRight, bottomLeft).Raw);

            Fix squared = FixVec2.DistanceSquared(topLeft, bottomRight);
            Assert.Equal(Fix.FromInt(2 * MaxSide * MaxSide), squared);
            Assert.Equal(1L << 31, squared.Raw);
            Assert.True(squared.Raw > int.MaxValue);
            Assert.Equal(squared, FixVec2.DistanceSquared(topRight, bottomLeft));

            // Hrana mapy: přesně 1024 dlaždic.
            Assert.Equal(Fix.FromInt(MaxSide), FixVec2.Distance(topLeft, topRight));
            Assert.Equal(Fix.FromInt(MaxSide * MaxSide), FixVec2.DistanceSquared(topLeft, bottomLeft));
        }

        /// <summary>
        /// Poslední bod uvnitř mapy (1024 − 1/1024, 1024 − 1/1024): odmocnina
        /// je správně zaokrouhlená dolů – ověřeno přes nerovnost r² ≤ S &lt; (r+1)².
        /// </summary>
        [Fact]
        public void LastPointInsideMap_IsFloorOfExactRoot()
        {
            long lastRaw = EdgeRaw - 1;
            var last = new FixVec2(Fix.FromRaw(lastRaw), Fix.FromRaw(lastRaw));

            long distance = last.Length().Raw;
            long exactSquare = 2 * lastRaw * lastRaw;

            Assert.Equal(LastPointDiagonalRaw, distance);
            Assert.True(distance * distance <= exactSquare);
            Assert.True((distance + 1) * (distance + 1) > exactSquare);
            Assert.Equal(exactSquare / Fix.Scale, last.LengthSquared().Raw);
        }

        /// <summary>
        /// Rozdíl dvou pozic může být až dvojnásobek mapy (např. dočasná pozice
        /// mimo mapu při odpuzování, nebo směr „od cíle“). Ani tady nic nepřeteče:
        /// −1024 … +1024 po obou osách.
        /// </summary>
        [Fact]
        public void DoubleMapRange_DoesNotOverflow()
        {
            FixVec2 a = FixVec2.FromInt(-MaxSide, -MaxSide);
            FixVec2 b = FixVec2.FromInt(MaxSide, MaxSide);

            Assert.Equal(DoubleDiagonalRaw, FixVec2.Distance(a, b).Raw);
            Assert.Equal(Fix.FromInt(8 * MaxSide * MaxSide), FixVec2.DistanceSquared(a, b));
            Assert.True((b - a).Normalized().Length() > Fix.One - Fix.FromRaw(3));
        }

        /// <summary>
        /// Součiny souřadnic v rohu mapy: 1024 · 1024 dlaždic jako <see cref="Fix"/>
        /// (mezivýsledek 2^40 surově), skalární a vektorový součin rohových vektorů.
        /// </summary>
        [Fact]
        public void CoordinateProducts_AtCorners_AreExact()
        {
            Fix edge = Fix.FromInt(MaxSide);
            Assert.Equal(Fix.FromInt(MaxSide * MaxSide), edge * edge);
            Assert.Equal(Fix.FromInt(2 * MaxSide * MaxSide), edge * edge + edge * edge);

            FixVec2 corner = FixVec2.FromInt(MaxSide, MaxSide);
            FixVec2 other = FixVec2.FromInt(MaxSide, -MaxSide);
            Assert.Equal(Fix.FromInt(2 * MaxSide * MaxSide), FixVec2.Dot(corner, corner));
            Assert.Equal(Fix.Zero, FixVec2.Dot(corner, other));               // kolmé
            Assert.Equal(Fix.FromInt(-2 * MaxSide * MaxSide), FixVec2.Cross(corner, other));
            Assert.Equal(edge, edge * edge / edge);
        }

        /// <summary>
        /// Pojistka v konstantách: dvojnásobek největší mapy se vejde do
        /// <see cref="FixVec2.MaxSafeComponentRaw"/> a druhá mocnina takového
        /// rozdílu má vůči <c>long</c> rezervu přes milion. Kdyby někdo zvětšil
        /// <see cref="Map.MaxSideTiles"/> nebo škálu <see cref="Fix"/>, test
        /// upozorní dřív, než to udělá desync.
        /// </summary>
        [Fact]
        public void Limits_LeaveSafetyMargin()
        {
            const long ReserveFactor = 1_000_000;
            long maxDifferenceRaw = 2 * EdgeRaw;
            Assert.True(maxDifferenceRaw <= FixVec2.MaxSafeComponentRaw);

            long sumOfSquares = 2 * maxDifferenceRaw * maxDifferenceRaw;
            Assert.True(sumOfSquares < long.MaxValue / ReserveFactor);
        }
    }
}
