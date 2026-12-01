using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Převede rozkaz „tyto jednotky jděte sem“ na stav pohybu jednotek:
    /// rozhodne, kdo letí přímo, kdo dostane vlastní cestu z A* a kdo
    /// půjde po společném flow fieldu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jednotky se rozdělí podle způsobu pohybu – každý vidí jiný graf
    /// (loď nejde po souši), takže každý potřebuje vlastní hledání cesty.
    /// V rámci jednoho způsobu pohybu:
    /// <list type="bullet">
    /// <item>bez hledání cesty (air) → přímý let;</item>
    /// <item>aspoň <see cref="MovementTuning.FlowFieldMinGroupSize"/> jednotek →
    /// JEDEN flow field pro všechny (stojí jako jedno prohledání oblasti,
    /// místo N hledání A*);</item>
    /// <item>méně jednotek → A* pro každou zvlášť.</item>
    /// </list>
    /// </para>
    /// <para>
    /// Všechny jednotky jednoho příkazu sdílejí číslo rozkazu
    /// (<see cref="Entity.MoveOrderId"/>) – podle něj u cíle poznají
    /// spoluhráče, který už dorazil (pravidlo příchodu v <see cref="MovementSystem"/>).
    /// </para>
    /// </remarks>
    internal static class MoveOrderPlanner
    {
        /// <summary>
        /// Vydá rozkaz k pohybu.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="units">
        /// Jednotky rozkazu – každá jen jednou a seřazené podle EntityId.
        /// DETERMINISMUS: na pořadí záleží (kdo je „referenční“ jednotka flow
        /// fieldu, pořadí hledání cest), proto ho zajišťuje volající.
        /// </param>
        /// <param name="target">Cílový bod (uvnitř mapy).</param>
        public static void Issue(World world, IReadOnlyList<Entity> units, FixVec2 target)
        {
            int orderId = world.AllocateMoveOrderId();
            TileCoord requestedTile = TileCoord.FromPosition(target);
            IReadOnlyList<MovementTypeDef> movementTypes = world.Map.Movement.MovementTypes;
            var sameMovement = new List<Entity>(units.Count);

            // DETERMINISMUS: způsoby pohybu v pořadí z dat, jednotky v pořadí ID.
            for (int movementIndex = 0; movementIndex < movementTypes.Count; movementIndex++)
            {
                sameMovement.Clear();
                foreach (Entity unit in units)
                {
                    if (unit.MovementIndex == movementIndex)
                    {
                        sameMovement.Add(unit);
                    }
                }

                if (sameMovement.Count == 0)
                {
                    continue;
                }

                if (!movementTypes[movementIndex].UsesPathfinding)
                {
                    foreach (Entity unit in sameMovement)
                    {
                        unit.StartDirect(orderId, target);
                    }

                    continue;
                }

                if (sameMovement.Count >= MovementTuning.FlowFieldMinGroupSize
                    && TryIssueFlowField(world, sameMovement, movementIndex, orderId, target, requestedTile))
                {
                    continue;
                }

                foreach (Entity unit in sameMovement)
                {
                    IssuePath(world, unit, orderId, target, requestedTile);
                }
            }
        }

        /// <summary>
        /// Konečný bod pohybu: přesně zadaný bod, když je jeho dlaždice
        /// dosažitelná; jinak střed náhradní (nejbližší dosažitelné) dlaždice.
        /// </summary>
        internal static FixVec2 FinalPoint(FixVec2 target, TileCoord requestedTile, TileCoord resolvedGoal)
        {
            return resolvedGoal == requestedTile ? target : resolvedGoal.Center;
        }

        /// <summary>
        /// Spočítá flow field pro skupinu. Referenční jednotkou je první (nejnižší ID):
        /// pole vede do cíle v JEJÍ oblasti dosažitelnosti. Jednotky z jiných
        /// oblastí (např. na ostrově) na poli cestu nemají a dostanou vlastní A*.
        /// </summary>
        /// <remarks>
        /// Pole se počítá jen tak daleko, aby pokrylo dlaždice všech jednotek
        /// (úkol 3.3, předčasné ukončení Dijkstry). Každá jednotka ve stejné
        /// oblasti proto na poli cestu MÁ; kdo se později ocitne mimo pole
        /// (vytlačení), přejde na záložní A* v <see cref="MovementSystem"/>.
        /// </remarks>
        /// <returns>False, když pole nejde spočítat (referenční jednotka na neprůchozí dlaždici).</returns>
        private static bool TryIssueFlowField(World world, List<Entity> units, int movementIndex, int orderId, FixVec2 target, TileCoord requestedTile)
        {
            Pathfinder pathfinder = world.Navigation.Pathfinder;
            // DETERMINISMUS: dlaždice v pořadí EntityId – první je referenční.
            // (Na pořadí ostatních výsledek nezávisí, limit je maximum cen.)
            var unitTiles = new TileCoord[units.Count];
            for (int i = 0; i < unitTiles.Length; i++)
            {
                unitTiles[i] = TileCoord.FromPosition(units[i].Position);
            }

            FlowField? field = pathfinder.BuildFlowField(movementIndex, requestedTile, unitTiles);
            if (field == null)
            {
                return false;
            }

            MoveGroup group = world.AddMoveGroup(movementIndex, requestedTile, field);
            FixVec2 finalPoint = FinalPoint(target, requestedTile, field.Goal);

            foreach (Entity unit in units)
            {
                if (field.HasRoute(TileCoord.FromPosition(unit.Position)))
                {
                    unit.StartFlowField(orderId, finalPoint, group.Id);
                }
                else
                {
                    IssuePath(world, unit, orderId, target, requestedTile);
                }
            }

            return true;
        }

        /// <summary>Najde jednotce vlastní cestu A*; když žádná neexistuje, jednotka zastaví.</summary>
        private static void IssuePath(World world, Entity unit, int orderId, FixVec2 target, TileCoord requestedTile)
        {
            TileCoord start = TileCoord.FromPosition(unit.Position);
            PathResult result = world.Navigation.Pathfinder.FindPath(unit.MovementIndex, start, requestedTile);
            if (!result.Found)
            {
                unit.Stop();
                return;
            }

            unit.StartPath(orderId, FinalPoint(target, requestedTile, result.Goal), ToArray(result.Waypoints));
        }

        /// <summary>Zkopíruje body cesty do pole, které si jednotka uloží jako svůj stav.</summary>
        internal static TileCoord[] ToArray(IReadOnlyList<TileCoord> waypoints)
        {
            var array = new TileCoord[waypoints.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = waypoints[i];
            }

            return array;
        }
    }
}
