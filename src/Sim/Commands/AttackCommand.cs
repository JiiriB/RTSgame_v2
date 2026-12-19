using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Systems.Combat;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „tyto jednotky, zaútočte na tento cíl“ (úkol 5.1). Cíl je nepřátelská
    /// jednotka nebo budova. Jednotky cíl pronásledují bez limitu vzdálenosti, dokud
    /// nezemře, nezmizí z dohledu, nebo hráč nedá jiný příkaz (<see cref="CombatSystem"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Validace podle znalosti týmu</b> (jako těžba a stavba): nepřátelská
    /// jednotka musí být pro tým hráče VIDĚT, budovu stačí ZNÁT (i naposledy viděnou
    /// v mlze). Odmítnutí tak nikdy neprozradí, co se děje v mlze – hráč na
    /// neviditelnou jednotku stejně kliknout nemůže.
    /// </para>
    /// <para>
    /// <b>Pravidlo „Cíle útoku“</b> (<see cref="TargetRules"/>): jednotky z výběru,
    /// které na cíl útočit nesmějí (bojovník zblízka na letce), se ignorují a dělají
    /// dál, co dělaly. Když nesmí žádná, příkaz se odmítne – CLAUDE.md: „neplatný
    /// cíl = příkaz se odmítne“.
    /// </para>
    /// </remarks>
    public sealed class AttackCommand : Command
    {
        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz k útoku jednotek <paramref name="unitIds"/> na <paramref name="targetId"/>.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitIds">Vybrané jednotky (pořadí ani duplicity nevadí).</param>
        /// <param name="targetId">Cíl: nepřátelská jednotka nebo budova.</param>
        public AttackCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, EntityId targetId)
            : base(playerId, tick)
        {
            this.unitIds = CommandUnits.Copy(unitIds);
            TargetId = targetId;
        }

        /// <summary>Vytvoří příkaz k útoku jedné jednotky.</summary>
        public AttackCommand(int playerId, int tick, EntityId unitId, EntityId targetId)
            : this(playerId, tick, new[] { unitId }, targetId)
        {
        }

        /// <summary>Vybrané jednotky.</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Cíl útoku.</summary>
        public EntityId TargetId { get; }

        /// <summary>
        /// Platný, když cíl je nepřítel, kterého tým hráče vidí (jednotka) nebo zná
        /// (budova), a ve výběru je aspoň jedna vlastní jednotka, která na něj smí
        /// útočit. Počet jednotek je omezen jako u <see cref="MoveCommand"/>.
        /// </summary>
        public override bool IsValid(World world)
        {
            if (unitIds.Length == 0 || unitIds.Length > MoveCommand.MaxUnits || !World.IsValidPlayer(PlayerId)
                || !TryGetTarget(world, out _))
            {
                return false;
            }

            foreach (EntityId id in unitIds)
            {
                if (world.TryGetEntity(id, out Entity? unit) && unit.OwnerId == PlayerId && CanAttack(world, unit))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            TryGetTarget(world, out FixVec2 targetPosition);

            // DETERMINISMUS: jednotky seřazené podle ID, bez duplicit.
            List<Entity> units = CommandUnits.SortedOwn(world, unitIds, PlayerId, unit => CanAttack(world, unit));
            CombatSystem.AssignCommanded(world, units, TargetId, targetPosition);
        }

        /// <summary>
        /// Najde cíl podle znalosti týmu hráče: viditelnou nepřátelskou jednotku,
        /// nebo známou nepřátelskou budovu. Vrátí jeho střed.
        /// </summary>
        private bool TryGetTarget(World world, out FixVec2 position)
        {
            position = FixVec2.Zero;
            int team = world.TeamOf(PlayerId);
            if (world.TryGetEntity(TargetId, out Entity? target))
            {
                if (target.Combatant == null || world.AreAllies(PlayerId, target.OwnerId) || !TargetSearch.IsVisibleTo(world, team, target))
                {
                    return false;
                }

                position = target.Position;
                return true;
            }

            KnownObject? known = world.Fog.GetKnowledge(team).Find(TargetId);
            if (known == null || known.Kind != KnownObjectKind.Building || world.AreAllies(PlayerId, known.OwnerId))
            {
                return false;
            }

            position = CombatGeometry.RectCenter(known.Origin, known.Width, known.Height);
            return true;
        }

        /// <summary>Smí jednotka hráče na cíl útočit (má souboj a pravidlo „Cíle útoku“ to dovolí)?</summary>
        private bool CanAttack(World world, Entity unit)
        {
            if (unit.Combatant == null)
            {
                return false;
            }

            return world.TryGetEntity(TargetId, out Entity? target)
                ? TargetRules.CanTargetUnit(world.Map, unit, target)
                : TargetRules.CanTargetBuilding(world.Map, unit);
        }
    }
}
