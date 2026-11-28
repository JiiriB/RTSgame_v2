using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Testovací „zápas“: pevný počet hráčů, každý s pevným počtem jednotek
    /// na pevných pozicích. Stejné volání = vždy stejný počáteční stav.
    /// </summary>
    /// <remarks>
    /// Jednotky hráče <c>p</c> (číslováno od 0) mají ID
    /// <c>p · UnitsPerPlayer + 1</c> až <c>(p + 1) · UnitsPerPlayer</c>,
    /// protože se vytvářejí postupně po hráčích. Generátor Commandů toho využívá.
    /// </remarks>
    public static class TestScenario
    {
        /// <summary>Počet hráčů (odpovídá největšímu zápasu 4v4).</summary>
        public const int PlayerCount = 8;

        /// <summary>Počet jednotek každého hráče.</summary>
        public const int UnitsPerPlayer = 25;

        /// <summary>Celkový počet jednotek ve scénáři.</summary>
        public const int TotalUnits = PlayerCount * UnitsPerPlayer;

        /// <summary>Strana čtvercové oblasti (v dlaždicích), kam se jednotky posílají – celá mapa <see cref="TestMaps.OpenLand"/>.</summary>
        public const int AreaSizeTiles = TestMaps.OpenLandSize;

        /// <summary>Okraj od kraje mapy (v dlaždicích) pro rozestavění jednotek.</summary>
        private const int StartMarginTiles = 10;

        /// <summary>Rozestup hráčů na ose X (v dlaždicích).</summary>
        private const int PlayerSpacingTiles = 30;

        /// <summary>Rozestup jednotek jednoho hráče na ose Y (v dlaždicích).</summary>
        private const int UnitSpacingTiles = 9;

        /// <summary>Počet různých rychlostí (1/4, 2/4, 3/4, 4/4 dlaždice za krok).</summary>
        private const int SpeedVariants = 4;

        /// <summary>
        /// Vytvoří simulaci se seedem <paramref name="seed"/> na mapě <see cref="TestMaps.OpenLand"/> a rozestavěnými jednotkami.
        /// </summary>
        public static Simulation Create(ulong seed)
        {
            var simulation = new Simulation(seed, TestMaps.OpenLand);

            for (int player = 0; player < PlayerCount; player++)
            {
                for (int unit = 0; unit < UnitsPerPlayer; unit++)
                {
                    FixVec2 position = FixVec2.FromInt(
                        StartMarginTiles + player * PlayerSpacingTiles,
                        StartMarginTiles + unit * UnitSpacingTiles);

                    // Různé rychlosti, aby jednotky nedorážely do cíle všechny naráz.
                    Fix speed = Fix.FromFraction(1 + unit % SpeedVariants, SpeedVariants);

                    simulation.World.CreateTestUnit(player, position, speed);
                }
            }

            return simulation;
        }

        /// <summary>První ID jednotky hráče <paramref name="player"/>.</summary>
        public static int FirstUnitIdOf(int player) => player * UnitsPerPlayer + 1;
    }
}
