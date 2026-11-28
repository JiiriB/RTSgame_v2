using System;
using Rts.Sim.Core;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy tabulkové goniometrie <see cref="FixMath"/>.
    /// </summary>
    /// <remarks>
    /// Testy SMÍ používat double (Math.Sin) jako referenci – nejsou součástí
    /// simulace a na stavu hry nic nezávisí. Do src/Sim double nepatří.
    /// </remarks>
    public class FixMathTests
    {
        /// <summary>
        /// Hlavní úhly dávají přesné hodnoty – důležité pro pohyb po osách
        /// (jednotka jdoucí „rovně doprava“ nesmí uhýbat).
        /// </summary>
        [Theory]
        [InlineData(0, 0L, 1024L)]        //   0°
        [InlineData(128, 724L, 724L)]     //  45°
        [InlineData(256, 1024L, 0L)]      //  90°
        [InlineData(512, 0L, -1024L)]     // 180°
        [InlineData(768, -1024L, 0L)]     // 270°
        [InlineData(1024, 0L, 1024L)]     // 360° = 0°
        [InlineData(-256, -1024L, 0L)]    // −90° = 270°
        public void SinCos_KeyAngles(int angle, long expectedSinRaw, long expectedCosRaw)
        {
            Assert.Equal(expectedSinRaw, FixMath.Sin(angle).Raw);
            Assert.Equal(expectedCosRaw, FixMath.Cos(angle).Raw);
        }

        /// <summary>
        /// NormalizeAngle převádí do 0 … 1023 i pro záporné a obří úhly
        /// (na rozdíl od operátoru %, který pro záporná čísla vrací záporný zbytek).
        /// </summary>
        [Theory]
        [InlineData(0, 0)]
        [InlineData(1023, 1023)]
        [InlineData(1024, 0)]
        [InlineData(1030, 6)]
        [InlineData(-1, 1023)]
        [InlineData(-1024, 0)]
        [InlineData(int.MaxValue, 1023)]
        [InlineData(int.MinValue, 0)]
        public void NormalizeAngle_WrapsIntoFullTurn(int angle, int expected)
        {
            Assert.Equal(expected, FixMath.NormalizeAngle(angle));
        }

        /// <summary>
        /// Tabulka odpovídá skutečnému sinu s chybou nejvýš 1/1024
        /// pro všech 1024 úhlů – kontrola, že tabulka v kódu není poškozená
        /// (např. ručním zásahem nebo špatným přegenerováním).
        /// </summary>
        [Fact]
        public void Sin_MatchesReferenceWithinOneRawUnit()
        {
            for (int angle = 0; angle < FixMath.FullTurn; angle++)
            {
                double radians = 2 * Math.PI * angle / FixMath.FullTurn;
                double expectedSin = Math.Sin(radians) * Fix.Scale;
                double expectedCos = Math.Cos(radians) * Fix.Scale;

                Assert.True(Math.Abs(FixMath.Sin(angle).Raw - expectedSin) <= 1.0, $"sin({angle})");
                Assert.True(Math.Abs(FixMath.Cos(angle).Raw - expectedCos) <= 1.0, $"cos({angle})");
            }
        }

        /// <summary>
        /// Periodicita: posun o celou otočku nic nemění – ani u záporných úhlů.
        /// </summary>
        [Fact]
        public void SinCos_ArePeriodic()
        {
            for (int angle = -2 * FixMath.FullTurn; angle <= 2 * FixMath.FullTurn; angle++)
            {
                Assert.Equal(FixMath.Sin(angle), FixMath.Sin(angle + FixMath.FullTurn));
                Assert.Equal(FixMath.Cos(angle), FixMath.Cos(angle - FixMath.FullTurn));
            }
        }

        /// <summary>
        /// Symetrie platí BIT PO BITU: sin(−x) = −sin(x), cos(−x) = cos(x),
        /// sin(180° − x) = sin(x). Díky čtvrtvlnné tabulce jsou zrcadlové
        /// pohyby jednotek přesně zrcadlové.
        /// </summary>
        [Fact]
        public void SinCos_SymmetriesAreExact()
        {
            for (int angle = 0; angle < FixMath.FullTurn; angle++)
            {
                Assert.Equal(-FixMath.Sin(angle), FixMath.Sin(-angle));
                Assert.Equal(FixMath.Cos(angle), FixMath.Cos(-angle));
                Assert.Equal(FixMath.Sin(angle), FixMath.Sin(FixMath.HalfTurn - angle));
                Assert.Equal(FixMath.Sin(angle + FixMath.QuarterTurn), FixMath.Cos(angle));
            }
        }

        /// <summary>
        /// Sinus v prvním kvadrantu (0° až 90°) neklesá – kontrola pořadí tabulky.
        /// </summary>
        [Fact]
        public void Sin_IsMonotonicInFirstQuadrant()
        {
            for (int angle = 1; angle <= FixMath.QuarterTurn; angle++)
            {
                Assert.True(FixMath.Sin(angle) >= FixMath.Sin(angle - 1), $"sin({angle})");
            }
        }

        /// <summary>
        /// Vektor (cos, sin) má délku ≈ 1 pro každý úhel (sin² + cos² = 1),
        /// s tolerancí 2/1024 kvůli zaokrouhlení tabulky.
        /// </summary>
        [Fact]
        public void FromAngle_HasUnitLength()
        {
            const long ToleranceRaw = 2;
            for (int angle = 0; angle < FixMath.FullTurn; angle++)
            {
                long length = FixVec2.FromAngle(angle).Length().Raw;
                Assert.True(Math.Abs(length - Fix.One.Raw) <= ToleranceRaw, $"úhel {angle}: {length}");
            }
        }

        /// <summary>
        /// Cos pro úhel blízko int.MaxValue: přičtení 90° přeteče int, ale výsledek
        /// musí být pořád správný (2^32 je násobek celé otočky).
        /// </summary>
        [Fact]
        public void Cos_NearIntMaxValue_DoesNotThrow()
        {
            Assert.Equal(FixMath.Cos(FixMath.NormalizeAngle(int.MaxValue)), FixMath.Cos(int.MaxValue));
        }
    }
}
