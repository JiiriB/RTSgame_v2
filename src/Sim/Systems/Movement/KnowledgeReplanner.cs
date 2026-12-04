using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Přeplánování po změně znalosti týmu (CLAUDE.md: „cestu znovu hledají jen
    /// jednotky týmu, jejichž trasa vede přes změněné dlaždice“).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Proč ne „přeplánovat všechny“: v zápase 8 × 200 jednotek uvidí některý
    /// tým změnu (vykácený strom, nová budova) klidně každých pár kroků. Nové
    /// A* pro stovky jednotek by krok simulace zbytečně prodražilo a jednotky
    /// by navíc „cukaly“, i když se jich změna netýká.
    /// </para>
    /// <para>
    /// Dva druhy pohybu:
    /// 1) <b>Vlastní cesta (A*)</b> – projde se zbytek cesty od současného bodu;
    ///    vede-li přes změněnou dlaždici (nebo přes roh šikmého kroku na ní),
    ///    jednotka hledá novou cestu podle aktuální znalosti. Uvolněná dlaždice
    ///    na cestě nikdy neleží (cesta nevede přes známou překážku), takže
    ///    přeplánování spouští jen nově objevené překážky – přesně podle pravidla.
    /// 2) <b>Flow field skupiny</b> – pole je funkcí znalosti týmu. Leží-li změna
    ///    v jeho dosahu (<see cref="FlowField.IsNearBox"/>), pole se hned přepočítá
    ///    (i uvolněná dlaždice může zkrátit cestu). Tím platí, že pole v cache
    ///    = pole spočítané znovu ze stavu (nutné pro načtení hry, viz
    ///    <see cref="NavigationRuntime.GetFlowField"/>).
    /// </para>
    /// <para>
    /// DETERMINISMUS: skupiny v pořadí čísla, jednotky v pořadí EntityId;
    /// značky změněných dlaždic jsou jen pomocné pole pro dotaz.
    /// </para>
    /// </remarks>
    internal static class KnowledgeReplanner
    {
        /// <summary>Okraj kolem spočítaných dlaždic pole, ve kterém změna pole ovlivní (sousední dlaždice).</summary>
        private const int FieldMargin = 1;

        /// <summary>
        /// Zajistí, že flow fieldy všech skupin jsou v cache – spočítané podle
        /// znalosti PŘED nadcházející změnou. Po načtení hry cache chybí; bez
        /// tohoto kroku by se pole poprvé spočítalo až z nové znalosti
        /// a porovnání „leží změna v dosahu pole?“ by mohlo dopadnout jinak
        /// než v běžící hře (desync).
        /// </summary>
        internal static void PrepareFlowFields(World world)
        {
            IReadOnlyList<MoveGroup> groups = world.MoveGroups;
            if (groups.Count == 0)
            {
                return;
            }

            NavigationRuntime navigation = world.Navigation;
            foreach (MoveGroup group in groups)
            {
                if (!navigation.HasFlowField(group.Id))
                {
                    navigation.GetFlowField(group, world.KnownObstacles(group.Team));
                }
            }
        }

        /// <summary>
        /// Přeplánuje skupiny a jednotky týmu <paramref name="team"/>, kterých se
        /// týká změna znalosti na dlaždicích <paramref name="changedTiles"/>.
        /// </summary>
        internal static void Run(World world, int team, List<int> changedTiles)
        {
            NavigationRuntime navigation = world.Navigation;
            bool[] marks = navigation.EnsureChangedMarks();
            foreach (int tile in changedTiles)
            {
                marks[tile] = true;
            }

            int[] known = world.KnownObstacles(team);
            ReplanFlowFields(world, navigation, team, changedTiles, known);
            ReplanPaths(world, navigation, team, marks, known);

            foreach (int tile in changedTiles)
            {
                marks[tile] = false;
            }
        }

        /// <summary>Přepočítá pole skupin týmu, v jejichž dosahu se znalost změnila.</summary>
        private static void ReplanFlowFields(World world, NavigationRuntime navigation, int team, List<int> changedTiles, int[] known)
        {
            int width = world.Map.Width;
            foreach (MoveGroup group in world.MoveGroups)
            {
                if (group.Team != team)
                {
                    continue;
                }

                FlowField field = navigation.GetFlowField(group, known);
                bool affected = false;
                foreach (int tile in changedTiles)
                {
                    if (field.IsNearBox(new TileCoord(tile % width, tile / width), FieldMargin))
                    {
                        affected = true;
                        break;
                    }
                }

                if (affected)
                {
                    RebuildGroup(world, navigation, group, known);
                }
            }
        }

        /// <summary>
        /// Spočítá pole skupiny znovu z dlaždic jejích jednotek (nový limit ceny),
        /// případně s novým cílem, když původní zakryl objekt.
        /// </summary>
        private static void RebuildGroup(World world, NavigationRuntime navigation, MoveGroup group, int[] known)
        {
            // DETERMINISMUS: jednotky v pořadí EntityId – první je referenční.
            var members = new List<Entity>();
            foreach (Entity entity in world.Entities)
            {
                if (entity.MoveMode == MoveMode.FlowField && entity.MoveGroupId == group.Id)
                {
                    members.Add(entity);
                }
            }

            world.KnowledgeReplanCount++;
            if (members.Count == 0)
            {
                // Skupinu nikdo nepoužívá (smaže se na konci pohybu). Pole se jen
                // zapomene – kdyby bylo potřeba, spočítá se znovu z aktuální znalosti.
                navigation.ForgetFlowField(group.Id);
                return;
            }

            var tiles = new TileCoord[members.Count];
            for (int i = 0; i < tiles.Length; i++)
            {
                tiles[i] = TileCoord.FromPosition(members[i].Position);
            }

            FlowField? field = navigation.Pathfinder.BuildFlowField(group.MovementIndex, group.RequestedGoal, tiles, known);
            if (field == null)
            {
                navigation.ForgetFlowField(group.Id);
                return;
            }

            TileCoord oldGoal = group.Goal;
            group.Replan(field.Goal, field.CostLimit);
            navigation.StoreFlowField(group.Id, field);
            if (field.Goal != oldGoal)
            {
                // Původní cíl zakryl objekt – jednotky míří na náhradní.
                foreach (Entity member in members)
                {
                    member.SetMoveTarget(field.Goal.Center);
                }
            }
        }

        /// <summary>Přeplánuje jednotky týmu s vlastní cestou, která vede přes změněné dlaždice.</summary>
        private static void ReplanPaths(World world, NavigationRuntime navigation, int team, bool[] marks, int[] known)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.MoveMode != MoveMode.Path
                    || navigation.IsAirLayer(entity.MovementIndex)
                    || world.TeamOf(entity.OwnerId) != team
                    || !PathCrosses(world.Map.Width, entity, marks))
                {
                    continue;
                }

                world.KnowledgeReplanCount++;
                TileCoord start = TileCoord.FromPosition(entity.Position);
                TileCoord targetTile = TileCoord.FromPosition(entity.MoveTarget);
                PathResult result = navigation.Pathfinder.FindPath(entity.MovementIndex, start, targetTile, known);
                if (!result.Found)
                {
                    entity.Stop();
                    continue;
                }

                entity.ReplacePath(MoveOrderPlanner.ToArray(result.Waypoints));
                if (result.Goal != targetTile)
                {
                    // Cílovou dlaždici zakryl objekt (nebo ji odřízl) – náhradní cíl.
                    entity.SetMoveTarget(result.Goal.Center);
                }
            }
        }

        /// <summary>
        /// Vede zbytek cesty jednotky (od současné dlaždice) přes označenou
        /// dlaždici – nebo přes roh šikmého kroku na ní (pravidlo rohů)?
        /// </summary>
        private static bool PathCrosses(int width, Entity entity, bool[] marks)
        {
            IReadOnlyList<TileCoord> path = entity.Path;
            TileCoord previous = TileCoord.FromPosition(entity.Position);
            for (int k = entity.PathIndex; k < path.Count; k++)
            {
                TileCoord tile = path[k];
                if (marks[(tile.Y * width) + tile.X])
                {
                    return true;
                }

                if (tile.X != previous.X && tile.Y != previous.Y
                    && (marks[(previous.Y * width) + tile.X] || marks[(tile.Y * width) + previous.X]))
                {
                    return true;
                }

                previous = tile;
            }

            return false;
        }
    }
}
