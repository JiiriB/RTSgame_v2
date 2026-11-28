using Rts.Sim.Core;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy hasheru stavu <see cref="StateHasher"/> (FNV-1a, 64 bitů).
    /// </summary>
    public class StateHasherTests
    {
        /// <summary>
        /// Shoda s oficiálními testovacími vektory FNV-1a 64 bitů
        /// (prázdný vstup, „a“, „foobar“). Ověřuje, že algoritmus je opravdu
        /// FNV-1a a ne jen „něco, co vypadá jako hash“ – správný standardní
        /// algoritmus půjde později ověřit i v jiném jazyce (např. na backendu).
        /// </summary>
        [Theory]
        [InlineData("", 0xCBF29CE484222325UL)]
        [InlineData("a", 0xAF63DC4C8601EC8CUL)]
        [InlineData("foobar", 0x85944171F73967E8UL)]
        public void MatchesOfficialFnv1aVectors(string input, ulong expected)
        {
            var hasher = new StateHasher();
            foreach (char c in input)
            {
                hasher.AddByte((byte)c);
            }

            Assert.Equal(expected, hasher.Value);
        }

        /// <summary>
        /// Čísla se rozkládají na bajty v pořadí little-endian: Add(ulong)
        /// je totéž jako 8× AddByte od nejnižšího bajtu. Na tom stojí nezávislost
        /// hashe na architektuře procesoru.
        /// </summary>
        [Fact]
        public void AddULong_IsLittleEndianBytes()
        {
            var whole = new StateHasher();
            whole.Add(0x0807060504030201UL);

            var bytes = new StateHasher();
            for (byte b = 1; b <= 8; b++)
            {
                bytes.AddByte(b);
            }

            Assert.Equal(bytes.Value, whole.Value);
        }

        /// <summary>
        /// Na pořadí vstupů záleží: (1, 2) má jiný hash než (2, 1).
        /// Proto je pořadí polí v hashi pevné a entity jdou v pořadí ID.
        /// </summary>
        [Fact]
        public void OrderOfInputs_Matters()
        {
            var a = new StateHasher();
            a.Add(1);
            a.Add(2);

            var b = new StateHasher();
            b.Add(2);
            b.Add(1);

            Assert.NotEqual(a.Value, b.Value);
        }
    }
}
