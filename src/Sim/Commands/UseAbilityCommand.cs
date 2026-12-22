using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;
using Rts.Sim.Systems.Combat;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „jednotko, sešli tuto aktivní schopnost na tento cíl“ (úkol 5.2),
    /// např. Magickou střelu na nepřátelskou jednotku.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Průběh:</b> příkaz zkontroluje schopnost a cíl (<see cref="Check"/>) a předá
    /// jednotku souboji (<see cref="CombatSystem.AssignAbility"/>). Je-li cíl v dosahu,
    /// schopnost se sešle ještě v tomto kroku; jinak jednotka jde k cíli a sešle ji,
    /// jakmile na něj dosáhne (PROVIZORNÍ). Mana, suroviny a cooldown se odečtou
    /// až při SESLÁNÍ – zrušené seslání (jiný příkaz, cíl zmizel) nestojí nic.
    /// </para>
    /// <para>
    /// <b>Validace podle znalosti týmu</b> (jako <see cref="AttackCommand"/>): cílem
    /// smí být jen nepřátelská jednotka, kterou tým hráče VIDÍ. Schopnost je útok
    /// na dálku, takže smí mířit i na letce (<see cref="TargetRules.CanAbilityTargetUnit"/>).
    /// </para>
    /// <para>
    /// <b>Odmítnutí s hláškou:</b> schopnost v cooldownu, nedostatek many či surovin
    /// a neplatný cíl se odmítnou a hráč dostane hlášku s důvodem
    /// (<see cref="AbilityProblemText"/>) – nic se neodečte.
    /// </para>
    /// </remarks>
    public sealed class UseAbilityCommand : Command
    {
        /// <summary>Vytvoří příkaz k seslání schopnosti <paramref name="abilityId"/> jednotkou <paramref name="unitId"/> na <paramref name="targetId"/>.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitId">Sesílající jednotka.</param>
        /// <param name="abilityId">Id schopnosti (z <c>abilities</c> typu jednotky).</param>
        /// <param name="targetId">Cíl: nepřátelská jednotka.</param>
        public UseAbilityCommand(int playerId, int tick, EntityId unitId, string abilityId, EntityId targetId)
            : base(playerId, tick)
        {
            UnitId = unitId;
            AbilityId = abilityId ?? string.Empty;
            TargetId = targetId;
        }

        /// <summary>Sesílající jednotka.</summary>
        public EntityId UnitId { get; }

        /// <summary>Id schopnosti.</summary>
        public string AbilityId { get; }

        /// <summary>Cíl schopnosti.</summary>
        public EntityId TargetId { get; }

        /// <summary>Platný, když <see cref="Check"/> nenajde žádný problém.</summary>
        public override bool IsValid(World world) => Check(world) == AbilityProblem.None;

        /// <summary>
        /// Zkontroluje příkaz a vrátí první problém (v pořadí: jednotka, schopnost,
        /// cíl, připravenost), nebo <see cref="AbilityProblem.None"/>. Nic nemění.
        /// </summary>
        public AbilityProblem Check(World world)
        {
            AbilityProblem problem = FindAbility(world, PlayerId, UnitId, AbilityId, out Entity? unit, out int index);
            if (problem != AbilityProblem.None)
            {
                return problem;
            }

            return IsValidTarget(world, unit!)
                ? AbilityEffects.CheckReady(world, unit!, index, beforeCombatPhase: true)
                : AbilityProblem.InvalidTarget;
        }

        /// <summary>
        /// Jde schopnost seslat, bez ohledu na cíl? Ptá se prezentace, než hráče nechá
        /// vybírat cíl (úkol 6.4) – stejná pravidla jako <see cref="Check"/>. Nic nemění.
        /// </summary>
        public static AbilityProblem CheckCaster(World world, int playerId, EntityId unitId, string abilityId)
        {
            AbilityProblem problem = FindAbility(world, playerId, unitId, abilityId, out Entity? unit, out int index);
            return problem != AbilityProblem.None ? problem : AbilityEffects.CheckReady(world, unit!, index, beforeCombatPhase: true);
        }

        /// <summary>Najde sesílatele a jeho aktivní schopnost, nebo vrátí důvod, proč to nejde.</summary>
        private static AbilityProblem FindAbility(World world, int playerId, EntityId unitId, string abilityId, out Entity? unit, out int index)
        {
            index = -1;
            if (!World.IsValidPlayer(playerId) || !world.TryGetEntity(unitId, out unit)
                || unit.OwnerId != playerId || unit.Combatant == null || unit.UnitType == null)
            {
                unit = null;
                return AbilityProblem.InvalidUnit;
            }

            index = unit.UnitType.IndexOfAbility(abilityId);
            if (index < 0)
            {
                return AbilityProblem.UnknownAbility;
            }

            return unit.UnitType.AbilityDefs[index].Type == AbilityType.Active ? AbilityProblem.None : AbilityProblem.NotActive;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            Entity unit = world.GetEntity(UnitId);
            Entity target = world.GetEntity(TargetId);
            CombatSystem.AssignAbility(world, unit, unit.UnitType!.IndexOfAbility(AbilityId), TargetId, target.Position);
        }

        /// <summary>Odmítnutý příkaz: hráč dostane hlášku s důvodem (cizí / neexistující jednotka hlášku nedostane).</summary>
        internal override void OnRejected(World world)
        {
            AbilityProblem problem = Check(world);
            if (problem != AbilityProblem.InvalidUnit)
            {
                world.Notify(PlayerId, NotificationKind.CommandRejected, UnitId, "Schopnost nelze použít: {0}", AbilityProblemText.Describe(problem));
            }
        }

        /// <summary>
        /// Cíl je živá nepřátelská jednotka, kterou tým hráče vidí a na kterou smí
        /// schopnost mířit (útok na dálku – i na letce).
        /// </summary>
        private bool IsValidTarget(World world, Entity caster)
        {
            return world.TryGetEntity(TargetId, out Entity? target)
                && target.Combatant != null
                && target.Combatant.Hp > Fix.Zero
                && !world.AreAllies(PlayerId, target.OwnerId)
                && TargetSearch.IsVisibleTo(world, world.TeamOf(PlayerId), target)
                && TargetRules.CanAbilityTargetUnit(world.Map, caster, target);
        }
    }
}
