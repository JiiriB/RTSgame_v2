using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Zkratky pro vytváření testovacích jednotek: pozemní jednotka s typickým
    /// poloměrem kolize, aby testy, které řeší jen pozici a rychlost,
    /// nemusely vypisovat všechny parametry.
    /// </summary>
    public static class TestUnits
    {
        /// <summary>Typický poloměr kolize jednotek z dat (2/5 dlaždice).</summary>
        public static readonly Fix DefaultRadius = Fix.FromFraction(2, 5);

        /// <summary>Index pozemního způsobu pohybu.</summary>
        public static int Ground => TestMaps.Movement("ground");

        /// <summary>Index létajícího způsobu pohybu.</summary>
        public static int Air => TestMaps.Movement("air");

        /// <summary>Vytvoří pozemní jednotku s poloměrem <see cref="DefaultRadius"/>.</summary>
        public static Entity CreateTestUnit(this World world, int ownerId, FixVec2 position, Fix moveSpeed)
        {
            return world.CreateEntity(ownerId, position, moveSpeed, Ground, DefaultRadius);
        }
    }
}
