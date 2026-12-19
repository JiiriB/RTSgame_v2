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

        /// <summary>
        /// Vytvoří „figurínu“: jednotku s pohybovými parametry typu <paramref name="type"/>
        /// (rychlost, způsob pohybu, poloměr, dohled), ale BEZ typu z dat – nemá souboj,
        /// sama neútočí a nedá se napadnout (úkol 5.1).
        /// </summary>
        /// <remarks>
        /// Pro testy pohybu se stojícími nepřáteli (tvrdé blokování 3.4, strop 4.9a):
        /// od úkolu 5.1 by skuteční nepřátelští bojovníci na sousedy zaútočili a test
        /// by místo pravidel pohybu měřil souboj. Útok zablokované skupiny na blokující
        /// nepřátele je samostatné pravidlo (úkol 5.3).
        /// </remarks>
        public static Entity CreatePassiveUnit(this World world, int ownerId, Rts.Sim.Data.UnitDef type, FixVec2 position)
        {
            int movement = world.Map.Movement.IndexOfMovement(type.MovementType);
            return world.CreateEntity(ownerId, position, type.MoveSpeed, movement, type.CollisionRadius, type.SightRange);
        }

        /// <summary>Vytvoří pozemní jednotku s poloměrem <see cref="DefaultRadius"/>.</summary>
        public static Entity CreateTestUnit(this World world, int ownerId, FixVec2 position, Fix moveSpeed)
        {
            return world.CreateEntity(ownerId, position, moveSpeed, Ground, DefaultRadius);
        }
    }
}
