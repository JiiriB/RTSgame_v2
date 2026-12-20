using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Převede rozkaz „tyto jednotky jděte sem“ na stav pohybu jednotek:
    /// určí společný cíl a parametry cílových míst a rozhodne, kdo letí přímo,
    /// kdo dostane vlastní cestu z A* a kdo půjde po společném flow fieldu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jednotky se rozdělí podle způsobu pohybu – každý vidí jiný graf
    /// (loď nejde po souši), takže každý potřebuje vlastní hledání cesty
    /// i vlastní cílová místa. V rámci jednoho způsobu pohybu:
    /// <list type="bullet">
    /// <item>všechny jednotky jdou nejdřív jen ke SPOLEČNÉMU cíli (fáze 1,
    /// pravidlo 3.6); cílové místo (<see cref="ArrivalSlots"/>) dostane jednotka
    /// až v okruhu příchodu (pravidlo 3.7, <see cref="MovementSystem"/>). Rozkaz
    /// si u každé jednotky uloží jen střed, počet míst a rozteč;</item>
    /// <item>bez hledání cesty (air) → přímý let ke společnému cíli;</item>
    /// <item>aspoň <see cref="MovementTuning.FlowFieldMinGroupSize"/> jednotek →
    /// JEDEN flow field ke společnému cíli pro všechny (stojí jako jedno
    /// prohledání, místo N hledání A*);</item>
    /// <item>méně jednotek → A* pro každou zvlášť ke společnému cíli.</item>
    /// </list>
    /// </para>
    /// <para>
    /// Všechny jednotky jednoho příkazu sdílejí číslo rozkazu
    /// (<see cref="Entity.MoveOrderId"/>) – podle něj se řídí přednost při
    /// čelním střetu (pravidlo B, <see cref="MovePriority"/>).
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
        /// fieldu, pořadí hledání cest, přiřazení míst při shodě vzdálenosti),
        /// proto ho zajišťuje volající.
        /// </param>
        /// <param name="target">Cílový bod (uvnitř mapy).</param>
        public static void Issue(World world, IReadOnlyList<Entity> units, FixVec2 target)
        {
            IssueCore(world, units, target, null, world.AllocateMoveOrderId());
        }

        /// <summary>
        /// Pošle jednu nově vyrobenou jednotku na bod shromáždění (úkol 4.4):
        /// dostane VLASTNÍ rozkaz (vlastní <see cref="Entity.MoveOrderId"/> – přednost
        /// podle pravidla B se řídí pořadím výroby), ale cílová místa sdílí se všemi
        /// jednotkami téhož bodu (<paramref name="arrival"/>), takže se u bodu
        /// rozmístí do společné mřížky a nevytlačují se navzájem ze středu.
        /// </summary>
        public static void IssueRally(World world, Entity unit, FixVec2 target, SharedArrival arrival)
        {
            IssueCore(world, new[] { unit }, target, arrival, world.AllocateMoveOrderId());
        }

        /// <summary>
        /// Vydá (nebo přeplánuje) cestu jednotkám, které následují spřátelenou jednotku
        /// (úkol 5.5), s DANÝM číslem rozkazu <paramref name="orderId"/>: přeplánování
        /// za pohybujícím se cílem je stále tentýž rozkaz, takže přednost podle pravidla B
        /// se nemění. Cílová místa sdílí skupina <paramref name="arrival"/> (jedna na příkaz).
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="units">Jednotky seřazené podle ID, bez duplicit (DETERMINISMUS).</param>
        /// <param name="target">Pozice cíle následování.</param>
        /// <param name="orderId">Číslo rozkazu z <see cref="World.AllocateMoveOrderId"/> při zadání příkazu.</param>
        /// <param name="arrival">Společná cílová místa kolem cíle.</param>
        public static void IssueFollow(World world, IReadOnlyList<Entity> units, FixVec2 target, int orderId, SharedArrival arrival)
        {
            IssueCore(world, units, target, arrival, orderId);
        }

        /// <summary>Společný výkon <see cref="Issue(World, IReadOnlyList{Entity}, FixVec2)"/>, <see cref="IssueRally"/> a <see cref="IssueFollow"/>.</summary>
        private static void IssueCore(World world, IReadOnlyList<Entity> units, FixVec2 target, SharedArrival? shared, int orderId)
        {
            TileCoord requestedTile = TileCoord.FromPosition(target);
            Map map = world.Map;
            IReadOnlyList<MovementTypeDef> movementTypes = map.Movement.MovementTypes;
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

                Fix spacing = shared?.Spacing ?? SlotSpacing(sameMovement);
                int slotCount = shared?.SlotCount ?? sameMovement.Count;
                int arrivalGroup = shared?.GroupId ?? orderId;
                if (!movementTypes[movementIndex].UsesPathfinding)
                {
                    foreach (Entity unit in sameMovement)
                    {
                        unit.StartDirect(orderId, target);
                        unit.SetArrival(target, slotCount, spacing, arrivalGroup);
                    }

                    continue;
                }

                // Společný cíl: zadaný bod, nebo nejbližší dosažitelné místo
                // v oblasti referenční jednotky (první podle ID) – podle znalosti
                // týmu (cíl na známé překážce se posune vedle ní).
                int[] known = world.KnownObstacles(world.TeamOf(sameMovement[0].OwnerId));
                int region = map.Regions.GetRegion(movementIndex, TileCoord.FromPosition(sameMovement[0].Position));
                FixVec2 center = target;
                if (region != ReachabilityRegions.NoRegion
                    && GoalResolver.TryResolve(map, known, movementIndex, region, requestedTile, out TileCoord resolved))
                {
                    center = FinalPoint(target, requestedTile, resolved);
                }

                if (sameMovement.Count < MovementTuning.FlowFieldMinGroupSize
                    || !TryIssueFlowField(world, sameMovement, center, movementIndex, orderId, requestedTile))
                {
                    foreach (Entity unit in sameMovement)
                    {
                        IssuePath(world, unit, orderId, center);
                    }
                }

                // Parametry cílových míst – jen jednotkám, které opravdu jdou
                // (jednotka bez cesty zastavila).
                foreach (Entity unit in sameMovement)
                {
                    if (unit.HasMoveTarget)
                    {
                        unit.SetArrival(center, slotCount, spacing, arrivalGroup);
                    }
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

        /// <summary>Rozteč cílových míst: 2 × největší poloměr ve skupině + mezera.</summary>
        private static Fix SlotSpacing(List<Entity> units)
        {
            Fix maxRadius = Fix.Zero;
            foreach (Entity unit in units)
            {
                maxRadius = Fix.Max(maxRadius, unit.CollisionRadius);
            }

            return (maxRadius * 2) + MovementTuning.SlotGap;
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
        private static bool TryIssueFlowField(World world, List<Entity> units, FixVec2 center, int movementIndex, int orderId, TileCoord requestedTile)
        {
            Pathfinder pathfinder = world.Navigation.Pathfinder;

            // DETERMINISMUS: dlaždice v pořadí EntityId – první je referenční.
            // (Na pořadí ostatních výsledek nezávisí, limit je maximum cen.)
            var unitTiles = new TileCoord[units.Count];
            for (int i = 0; i < unitTiles.Length; i++)
            {
                unitTiles[i] = TileCoord.FromPosition(units[i].Position);
            }

            // Pole podle znalosti týmu – pathfinder neví víc než hráč.
            int team = world.TeamOf(units[0].OwnerId);
            FlowField? field = pathfinder.BuildFlowField(movementIndex, requestedTile, unitTiles, world.KnownObstacles(team));
            if (field == null)
            {
                return false;
            }

            MoveGroup group = world.AddMoveGroup(movementIndex, team, requestedTile, field);
            for (int i = 0; i < units.Count; i++)
            {
                Entity unit = units[i];
                if (field.HasRoute(TileCoord.FromPosition(unit.Position)))
                {
                    unit.StartFlowField(orderId, center, group.Id);
                }
                else
                {
                    IssuePath(world, unit, orderId, center);
                }
            }

            return true;
        }

        /// <summary>
        /// Najde jednotce vlastní cestu A* na bod <paramref name="point"/>
        /// (společný cíl); když žádná neexistuje, jednotka zastaví.
        /// </summary>
        private static void IssuePath(World world, Entity unit, int orderId, FixVec2 point)
        {
            TileCoord start = TileCoord.FromPosition(unit.Position);
            TileCoord pointTile = TileCoord.FromPosition(point);
            PathResult result = world.Navigation.Pathfinder.FindPath(unit.MovementIndex, start, pointTile, world.KnownObstacles(world.TeamOf(unit.OwnerId)));
            if (!result.Found)
            {
                unit.Stop();
                return;
            }

            unit.StartPath(orderId, FinalPoint(point, pointTile, result.Goal), ToArray(result.Waypoints));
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
