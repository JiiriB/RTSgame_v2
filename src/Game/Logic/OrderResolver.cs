using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Překládá kliknutí hráče na Commandy (úkol 6.2) – „kontextový příkaz“
    /// pravého tlačítka, útok za pohybu a stavbu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Pravé tlačítko podle cíle</b> (rozhodnuto 12/2026):
    /// vybrané vlastní jednotky + zem = pohyb, + nepřítel = útok, + ložisko = těžba
    /// (stavitelé; ostatní jen dojdou), + vlastní nedokončená budova = pokračovat
    /// ve stavbě (stavitelé; ostatní dojdou), + spřátelená jednotka = následuj;
    /// vybraná vlastní budova + cokoli = bod shromáždění.
    /// </para>
    /// <para>
    /// Rozhoduje jen to, co hráč vidí (<see cref="PickTarget"/> pochází ze zobrazení).
    /// Simulace každý příkaz stejně ověří znovu, v kroku vykonání – mezitím se stav
    /// mohl změnit. Prezentace proto nemusí být „chytrá“; musí jen poslat to, co hráč
    /// myslel. Jednotky, které úkol neumí (bojovník u ložiska), příkaz sám vynechá –
    /// tady jim proto dáváme zvláštní příkaz k pohybu.
    /// </para>
    /// <para>
    /// Je to čistá funkce (vstup → seznam Commandů) bez Godotu, takže jde celá
    /// otestovat: <c>OrderResolverTests</c>.
    /// </para>
    /// </remarks>
    public static class OrderResolver
    {
        /// <summary>
        /// Příkaz pravého tlačítka.
        /// </summary>
        /// <param name="world">Stav (jen čtení).</param>
        /// <param name="playerId">Místní hráč.</param>
        /// <param name="tick">Krok vykonání (<see cref="CommandScheduler.NextTick"/>).</param>
        /// <param name="selection">Výběr.</param>
        /// <param name="target">Objekt pod kurzorem, nebo <see cref="PickTarget.None"/>.</param>
        /// <param name="ground">Bod na zemi pod kurzorem (uvnitř mapy).</param>
        public static IssuedOrder Resolve(World world, int playerId, int tick, Selection selection, PickTarget target, FixVec2 ground)
        {
            if (selection.Kind == SelectionKind.OwnBuilding)
            {
                return RallyPoint(world, playerId, tick, selection.Single, target, ground);
            }

            List<Entity> units = OwnUnits(world, playerId, selection);
            if (units.Count == 0)
            {
                return IssuedOrder.Nothing;
            }

            List<EntityId> all = Ids(units);
            switch (target.Kind)
            {
                case PickKind.Unit when !world.AreAllies(playerId, target.OwnerId):
                case PickKind.Building when !world.AreAllies(playerId, target.OwnerId):
                    return Single(OrderKind.Attack, target.Center, new AttackCommand(playerId, tick, all, target.Id));

                case PickKind.Unit:
                    return Single(OrderKind.Follow, target.Center, new FollowCommand(playerId, tick, all, target.Id));

                case PickKind.Deposit:
                    return SplitBuilders(units, OrderKind.Gather, ground, playerId, tick, builders => new GatherCommand(playerId, tick, builders, target.Id));

                case PickKind.Building when target.UnderConstruction && target.OwnerId == playerId:
                    return SplitBuilders(units, OrderKind.Build, ground, playerId, tick, builders => new ContinueBuildCommand(playerId, tick, builders, target.Id));

                default:
                    // Zem, hotová vlastní či spojenecká budova: dojít na místo kliknutí.
                    return Single(OrderKind.Move, ground, new MoveCommand(playerId, tick, all, ground));
            }
        }

        /// <summary>Útok za pohybu (A + levé tlačítko) na bod na zemi.</summary>
        public static IssuedOrder AttackMove(World world, int playerId, int tick, Selection selection, FixVec2 ground)
        {
            List<Entity> units = OwnUnits(world, playerId, selection);
            return units.Count == 0
                ? IssuedOrder.Nothing
                : Single(OrderKind.AttackMove, ground, new AttackMoveCommand(playerId, tick, Ids(units), ground));
        }

        /// <summary>
        /// Seslání schopnosti jedinou vybranou jednotkou na objekt pod kurzorem (úkol 6.4).
        /// Příkaz vznikne, jen když projde kontrolou simulace (<see cref="UseAbilityCommand.Check"/>);
        /// jinak hráč hned dostane důvod a může zkusit jiný cíl.
        /// </summary>
        public static IssuedOrder Ability(World world, int playerId, int tick, Selection selection, string abilityId, PickTarget target, out AbilityProblem problem)
        {
            Entity? caster = AbilityTool.CasterOf(world, playerId, selection);
            if (caster == null)
            {
                problem = AbilityProblem.InvalidUnit;
                return IssuedOrder.Nothing;
            }

            var command = new UseAbilityCommand(playerId, tick, caster.Id, abilityId, target.Id);
            problem = command.Check(world);
            return problem == AbilityProblem.None ? Single(OrderKind.Ability, target.Center, command) : IssuedOrder.Nothing;
        }

        /// <summary>
        /// Stavba budovy: zkontroluje místo podle znalosti týmu (krok 1, <see cref="BuildCommand.Check"/>)
        /// a jen při úspěchu vrátí příkaz. Důvod odmítnutí jde hráči ukázat hned.
        /// </summary>
        public static IssuedOrder Build(World world, int playerId, int tick, Selection selection, BuildingDef type, TileCoord origin, out BuildProblem problem)
        {
            List<Entity> units = OwnUnits(world, playerId, selection);
            var command = new BuildCommand(playerId, tick, Ids(units), type.Id, origin);
            problem = command.Check(world);
            if (problem != BuildProblem.None)
            {
                return IssuedOrder.Nothing;
            }

            var center = new FixVec2(
                Fix.FromInt(origin.X) + Fix.FromFraction(type.Width, 2),
                Fix.FromInt(origin.Y) + Fix.FromFraction(type.Height, 2));
            return Single(OrderKind.Build, center, command);
        }

        /// <summary>Vybraná vlastní budova: pravé tlačítko nastaví bod shromáždění.</summary>
        private static IssuedOrder RallyPoint(World world, int playerId, int tick, EntityId buildingId, PickTarget target, FixVec2 ground)
        {
            if (!world.TryGetBuilding(buildingId, out Building? building) || building.OwnerId != playerId
                || building.Type.Produces.Count == 0 || target.Id == buildingId)
            {
                return IssuedOrder.Nothing;
            }

            Command command = target.Kind switch
            {
                PickKind.Deposit => new SetRallyPointCommand(playerId, tick, buildingId, target.Id),
                PickKind.Unit or PickKind.Building => SetRallyPointCommand.OnObject(playerId, tick, buildingId, target.Id),
                _ => new SetRallyPointCommand(playerId, tick, buildingId, ground),
            };
            FixVec2 marker = target.Kind == PickKind.None ? ground : target.Center;
            return Single(OrderKind.Rally, marker, command);
        }

        /// <summary>
        /// Stavitelé dostanou zvláštní příkaz (těžba / stavba), ostatní jednotky jen
        /// dojdou na místo kliknutí. Bez stavitelů je to obyčejný pohyb.
        /// </summary>
        private static IssuedOrder SplitBuilders(List<Entity> units, OrderKind kind, FixVec2 ground, int playerId, int tick, System.Func<List<EntityId>, Command> builderCommand)
        {
            var builders = new List<EntityId>();
            var others = new List<EntityId>();
            foreach (Entity unit in units)
            {
                (unit.UnitType?.Role == UnitRole.Builder ? builders : others).Add(unit.Id);
            }

            var commands = new List<Command>();
            if (builders.Count > 0)
            {
                commands.Add(builderCommand(builders));
            }

            if (others.Count > 0)
            {
                commands.Add(new MoveCommand(playerId, tick, others, ground));
            }

            return new IssuedOrder(builders.Count > 0 ? kind : OrderKind.Move, ground, commands);
        }

        /// <summary>Žijící vlastní jednotky z výběru.</summary>
        private static List<Entity> OwnUnits(World world, int playerId, Selection selection)
        {
            var result = new List<Entity>();
            if (selection.Kind != SelectionKind.OwnUnits)
            {
                return result;
            }

            foreach (Entity unit in selection.LiveUnits(world))
            {
                if (unit.OwnerId == playerId)
                {
                    result.Add(unit);
                }
            }

            return result;
        }

        private static List<EntityId> Ids(List<Entity> units)
        {
            var ids = new List<EntityId>(units.Count);
            foreach (Entity unit in units)
            {
                ids.Add(unit.Id);
            }

            return ids;
        }

        private static IssuedOrder Single(OrderKind kind, FixVec2 marker, Command command)
            => new IssuedOrder(kind, marker, new List<Command> { command });
    }
}
