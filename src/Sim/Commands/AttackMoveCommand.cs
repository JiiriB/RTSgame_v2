using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „tyto jednotky, jděte na tento bod a cestou bojujte“ – útok za pohybu
    /// (úkol 5.3). Skupina jde k bodu jako při <see cref="MoveCommand"/>, ale jakmile
    /// se v dohledu objeví nepřítel, na kterého smí útočit (pravidlo „Cíle útoku“),
    /// zaútočí na něj. Po zničení cíle nebo jeho ztrátě z dohledu pokračuje k bodu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Proč samostatný příkaz:</b> <see cref="MoveCommand"/> nikdy neútočí (pravidlo
    /// 4.5a) – hráč tak může jednotky stáhnout z boje. Útok za pohybu je opačná volba:
    /// „prober se k cíli“. V RTS se obvykle zadává klávesou (A + klik); ovládání
    /// v HUD přijde s úkolem 6.2.
    /// </para>
    /// <para>
    /// <b>Jak to funguje:</b> příkaz jednotkám vydá obyčejný rozkaz pohybu a navíc jim
    /// nastaví příznak útoku za pohybu s cílovým bodem
    /// (<see cref="Combatant.SetAttackMove"/>). Zbytek dělá <see cref="CombatSystem"/>:
    /// jednotka s příznakem hledá cíl i za chůze (výběr cíle a limit pronásledování
    /// od místa zpozorování) a po boji ji vrátí na cestu k bodu. Pohyb ani souboj tak
    /// nepotřebují žádnou zvláštní cestu kódu – útok za pohybu je jen jejich spojení.
    /// </para>
    /// <para>
    /// Stavitel má útok, takže pro něj platí stejná pravidla jako pro ostatní jednotky –
    /// útok za pohybu je příkaz hráče k útoku (rozhodnuto 12/2026). Jednotky bez útoku
    /// (poškození 0) příkaz plní jako obyčejný pohyb. Validace je stejná jako u
    /// <see cref="MoveCommand"/>.
    /// </para>
    /// </remarks>
    public sealed class AttackMoveCommand : Command
    {
        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz k útoku za pohybu skupiny <paramref name="unitIds"/> na bod <paramref name="target"/>.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitIds">Vybrané jednotky (pořadí ani duplicity nevadí).</param>
        /// <param name="target">Cílový bod v dlaždicích.</param>
        public AttackMoveCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, FixVec2 target)
            : base(playerId, tick)
        {
            this.unitIds = CommandUnits.Copy(unitIds);
            Target = target;
        }

        /// <summary>Vytvoří příkaz k útoku za pohybu jedné jednotky.</summary>
        public AttackMoveCommand(int playerId, int tick, EntityId unitId, FixVec2 target)
            : this(playerId, tick, new[] { unitId }, target)
        {
        }

        /// <summary>Vybrané jednotky.</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Cílový bod v dlaždicích.</summary>
        public FixVec2 Target { get; }

        /// <summary>
        /// Platný za stejných podmínek jako <see cref="MoveCommand"/>: cíl uvnitř světa,
        /// 1 až <see cref="MoveCommand.MaxUnits"/> jednotek, aspoň jedna vlastní existuje.
        /// </summary>
        public override bool IsValid(World world)
        {
            if (unitIds.Length == 0 || unitIds.Length > MoveCommand.MaxUnits || !world.IsInsideWorld(Target))
            {
                return false;
            }

            foreach (EntityId id in unitIds)
            {
                if (world.TryGetEntity(id, out Entity? unit) && unit.OwnerId == PlayerId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            // DETERMINISMUS: jednotky seřazené podle ID, bez duplicit.
            List<Entity> units = CommandUnits.SortedOwn(world, unitIds, PlayerId, _ => true);
            foreach (Entity unit in units)
            {
                // Jako každý rozkaz hráče: zruší těžbu, stavbu i předchozí útok.
                unit.Gatherer?.ClearTask();
                unit.Constructor?.ClearTask();
                unit.Combatant?.ClearOrder();
                unit.Follow = null;
                unit.Combatant?.SetAttackMove(Target);
            }

            MoveOrderPlanner.Issue(world, units, Target);
        }
    }
}
