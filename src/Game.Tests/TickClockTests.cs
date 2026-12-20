using Rts.Game.Logic;
using Xunit;

namespace Rts.Game.Tests
{
    /// <summary>
    /// Testy hodin herního taktu: simulace musí běžet 10 kroků za sekundu
    /// nezávisle na FPS, a <see cref="TickClock.Alpha"/> musí říkat, jak daleko
    /// mezi kroky jsme (podklad interpolace).
    /// </summary>
    public class TickClockTests
    {
        /// <summary>Přesnost porovnání alfy (float).</summary>
        private const float Tolerance = 1e-4f;

        /// <summary>
        /// Při 60 i 144 FPS uběhne za sekundu reálného času právě 10 kroků.
        /// Kdyby počet kroků závisel na FPS, hra by na rychlejším počítači běžela
        /// rychleji – a v multiplayeru by se hráči rozešli.
        /// </summary>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        [InlineData(144)]
        public void OneSecond_RunsTenTicks_AtAnyFrameRate(int fps)
        {
            var clock = new TickClock();
            int ticks = 0;
            for (int frame = 0; frame < fps; frame++)
            {
                ticks += clock.Advance(1.0 / fps);
            }

            // Sčítání 1/fps v double může skončit těsně pod 1 s → 9 nebo 10 kroků;
            // deset se musí doplnit nejpozději v dalším snímku.
            ticks += ticks < 10 ? clock.Advance(1.0 / fps) : 0;
            Assert.Equal(10, ticks);
        }

        /// <summary>Zbytek času mezi kroky je <see cref="TickClock.Alpha"/>: 0,25 s = 2 kroky a polovina dalšího.</summary>
        [Fact]
        public void Alpha_IsFractionOfNextTick()
        {
            var clock = new TickClock();
            Assert.Equal(2, clock.Advance(0.25));
            Assert.InRange(clock.Alpha, 0.5f - Tolerance, 0.5f + Tolerance);
        }

        /// <summary>
        /// Po dlouhém zaseknutí (3 s) proběhne nejvýš <see cref="TickClock.MaxTicksPerFrame"/>
        /// kroků a zbytek se zahodí – jinak by hra dohnala 30 kroků najednou a zasekla
        /// se znovu („spirála smrti“).
        /// </summary>
        [Fact]
        public void LongFrame_IsCapped_AndBacklogDropped()
        {
            var clock = new TickClock();
            Assert.Equal(TickClock.MaxTicksPerFrame, clock.Advance(3.0));
            Assert.InRange(clock.Alpha, 0f, 1f);
            Assert.True(clock.Advance(0.01) <= 1, "Zahozené zpoždění se nesmí dohánět v dalších snímcích.");
        }

        /// <summary>Pozastavená hra (herní menu) nepouští žádné kroky a čas nesčítá.</summary>
        [Fact]
        public void Paused_RunsNoTicks()
        {
            var clock = new TickClock { Paused = true };
            Assert.Equal(0, clock.Advance(1.0));
            clock.Paused = false;
            Assert.Equal(0, clock.Advance(0.05));
        }
    }
}
