using System.Diagnostics.CodeAnalysis;
using Rts.Sim.Core;
using Rts.Sim.Systems.Movement;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Ladicí pohled na ODVOZENÁ data pohybu – flow fieldy skupin, cílová místa
    /// a prostorovou mřížku. Používá ho ladicí panel prezentace (F3, úkol 6.1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pravidlo „prezentace stav jen čte“ (CLAUDE.md, sekce 2) platí i pro cache:
    /// pohled nic nepočítá do zásoby ani nemaže. Flow field vrací jen tehdy, když
    /// už v cache je (<see cref="TryGetFlowField"/>), a cílová místa počítá znovu
    /// mimo cache (<see cref="TryGetSlotPosition"/>). Kdyby ladicí panel plnil
    /// cache, hra se zapnutým panelem by se sice nerozešla (cache je odvozená
    /// a deterministická), ale měřený čas kroku by lhal.
    /// </para>
    /// <para>
    /// Je to struktura-obálka nad <see cref="World"/> – nevzniká žádný nový stav.
    /// </para>
    /// </remarks>
    public readonly struct NavigationDebugView
    {
        /// <summary>Velikost buňky prostorové mřížky odpuzování v dlaždicích.</summary>
        public const int SpatialGridCellSizeTiles = SpatialGrid.CellSizeTiles;

        private readonly World world;

        /// <summary>Vytvoří pohled nad světem. Volá <see cref="World.NavigationDebug"/>.</summary>
        internal NavigationDebugView(World world)
        {
            this.world = world;
        }

        /// <summary>
        /// Flow field skupiny pohybu, pokud ho simulace už spočítala a má ho v cache.
        /// </summary>
        /// <param name="moveGroupId">Id skupiny (<see cref="MoveGroup.Id"/>).</param>
        /// <param name="field">Pole, nebo null.</param>
        /// <returns>True, pokud je pole v cache.</returns>
        public bool TryGetFlowField(int moveGroupId, [MaybeNullWhen(false)] out FlowField field)
            => world.Navigation.TryGetCachedFlowField(moveGroupId, out field);

        /// <summary>
        /// Pozice cílového místa, které jednotka dostala při příchodu (úkol 3.7).
        /// </summary>
        /// <param name="entity">Jednotka.</param>
        /// <param name="slot">Pozice místa (střed), nebo nula.</param>
        /// <returns>False, když jednotka žádné cílové místo nemá.</returns>
        /// <remarks>
        /// Rozložení míst se spočítá znovu ze stejných parametrů jako v simulaci
        /// (<see cref="Entity.ArrivalCenter"/>, <see cref="Entity.SlotCount"/>,
        /// <see cref="Entity.SlotSpacing"/>), takže vyjde stejně – ale cache
        /// simulace se nedotkne. VÝKON: jen pro ladění, počítá se pokaždé znovu.
        /// </remarks>
        public bool TryGetSlotPosition(Entity entity, out FixVec2 slot)
        {
            slot = FixVec2.Zero;
            if (entity.SlotIndex == Entity.NoSlot || entity.SlotCount <= 0)
            {
                return false;
            }

            bool air = world.Navigation.IsAirLayer(entity.MovementIndex);
            FixVec2[] layout = ArrivalSlots.Generate(world.Map, entity.MovementIndex, air, entity.ArrivalCenter, entity.SlotCount, entity.SlotSpacing);
            if (entity.SlotIndex >= layout.Length)
            {
                return false;
            }

            slot = layout[entity.SlotIndex];
            return true;
        }
    }
}
