using Rts.Sim.Core;
using Rts.Sim.Data;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy pravidel zápisu: tvar id a zlomky.
    /// </summary>
    public class DataFormatTests
    {
        /// <summary>
        /// Platné id: malá písmena, číslice, podtržítko, začíná písmenem.
        /// Velká písmena jsou zakázaná – Windows a Linux se liší v rozlišování
        /// velikosti písmen v názvech souborů.
        /// </summary>
        [Theory]
        [InlineData("elves_archer", true)]
        [InlineData("a", true)]
        [InlineData("unit2", true)]
        [InlineData("", false)]
        [InlineData("Elves_archer", false)]
        [InlineData("2unit", false)]
        [InlineData("_unit", false)]
        [InlineData("elves-archer", false)]
        [InlineData("elves archer", false)]
        [InlineData("lučištník", false)]
        public void IsValidId(string id, bool expected)
        {
            Assert.Equal(expected, DataFormat.IsValidId(id));
        }

        /// <summary>Zlomky a celá čísla v textu se převedou přesně (zaokrouhlení k nule).</summary>
        [Theory]
        [InlineData("3/10", 3, 10)]
        [InlineData("1/2", 1, 2)]
        [InlineData("-1/2", -1, 2)]
        [InlineData("7", 7, 1)]
        [InlineData("0", 0, 1)]
        [InlineData("1/3", 1, 3)]
        public void TryParseFix_AcceptsFractions(string text, long numerator, long denominator)
        {
            Assert.True(DataFormat.TryParseFix(text, out Fix value));
            Assert.Equal(Fix.FromFraction(numerator, denominator), value);
        }

        /// <summary>
        /// Neplatné zápisy se odmítnou: desetinná čárka i tečka (determinismus),
        /// nulový jmenovatel, záporný jmenovatel, mezery, prázdný text, obří čísla.
        /// </summary>
        [Theory]
        [InlineData("1.5")]
        [InlineData("1,5")]
        [InlineData("1/0")]
        [InlineData("1/-2")]
        [InlineData(" 1/2")]
        [InlineData("1 / 2")]
        [InlineData("")]
        [InlineData("/2")]
        [InlineData("1/")]
        [InlineData("abc")]
        [InlineData("99999999999/1")]
        public void TryParseFix_RejectsInvalid(string text)
        {
            Assert.False(DataFormat.TryParseFix(text, out _));
        }
    }
}
