using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „tyto jednotky, jděte na tento bod“. Jednotky najdou cestu
    /// (A* pro jednotlivce a malé skupiny, flow field pro velké skupiny,
    /// přímý let pro letce) a u cíle se seskupí.
    /// </summary>
    /// <remarks>
    /// Jeden příkaz pro celý výběr hráče, ne příkaz na jednotku: jen tak simulace
    /// ví, že jednotky patří k sobě – sdílejí flow field a u cíle se poznají
    /// podle společného čísla rozkazu (pravidlo příchodu v <see cref="Systems.MovementSystem"/>).
    /// </remarks>
    public sealed class MoveCommand : Command
    {
        /// <summary>
        /// Nejvíc jednotek v jednom příkazu. Hráč má nejvýš 200 populace (s převzatými
        /// jednotkami spoluhráče může mít víc), takže 500 bohatě stačí. Limit chrání
        /// simulaci před upraveným klientem, který by poslal milion ID.
        /// PROVIZORNÍ.
        /// </summary>
        public const int MaxUnits = 500;

        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz k přesunu jedné jednotky <paramref name="unitId"/> na <paramref name="target"/>.</summary>
        public MoveCommand(int playerId, int tick, EntityId unitId, FixVec2 target)
            : this(playerId, tick, new[] { unitId }, target)
        {
        }

        /// <summary>Vytvoří příkaz k přesunu skupiny jednotek <paramref name="unitIds"/> na <paramref name="target"/>.</summary>
        public MoveCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, FixVec2 target)
            : base(playerId, tick)
        {
            if (unitIds == null)
            {
                throw new ArgumentNullException(nameof(unitIds));
            }

            // Kopie: Command je neměnný, volající může svůj seznam dál měnit.
            this.unitIds = new EntityId[unitIds.Count];
            for (int i = 0; i < this.unitIds.Length; i++)
            {
                this.unitIds[i] = unitIds[i];
            }

            Target = target;
        }

        /// <summary>Jednotky, které se mají pohnout (v pořadí, v jakém je hráč vybral).</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Cílový bod v dlaždicích.</summary>
        public FixVec2 Target { get; }

        /// <summary>
        /// Platný, pokud cíl leží uvnitř světa, seznam má 1 až <see cref="MaxUnits"/>
        /// položek a aspoň jedna jednotka existuje a patří hráči, který příkaz vydal.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Proč stačí „aspoň jedna“: příkaz se vykoná až o pár kroků později
        /// (lockstep) a mezitím mohla některá jednotka zemřít. Odmítnout kvůli
        /// tomu celý rozkaz by hráče zbytečně trestalo. Neplatné jednotky
        /// (mrtvé, cizí, zdvojené) se při vykonání přeskočí – na všech
        /// počítačích stejně, protože to závisí jen na stavu světa.
        /// </para>
        /// <para>
        /// Kontrola cíle není jen kosmetika: příkaz může přijít ze sítě
        /// od upraveného klienta. Obří souřadnice by při výpočtu vzdálenosti
        /// přetekla a shodila simulaci všem hráčům.
        /// </para>
        /// </remarks>
        public override bool IsValid(World world)
        {
            if (unitIds.Length == 0 || unitIds.Length > MaxUnits || !world.IsInsideWorld(Target))
            {
                return false;
            }

            foreach (EntityId id in unitIds)
            {
                if (IsOwnUnit(world, id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc />
        internal override void Execute(World world)
        {
            // DETERMINISMUS: jednotky se předávají seřazené podle ID a bez duplicit –
            // výsledek nesmí záviset na pořadí, ve kterém je hráč označil.
            // Array.Sort nad int je pro stejný vstup vždy stejný (u celých čísel
            // nemá „nestabilita“ řazení žádný viditelný efekt – stejná čísla jsou nerozlišitelná).
            var sortedIds = new int[unitIds.Length];
            for (int i = 0; i < sortedIds.Length; i++)
            {
                sortedIds[i] = unitIds[i].Value;
            }

            Array.Sort(sortedIds);

            var units = new List<Entity>(sortedIds.Length);
            for (int i = 0; i < sortedIds.Length; i++)
            {
                if (i > 0 && sortedIds[i] == sortedIds[i - 1])
                {
                    continue;
                }

                if (world.TryGetEntity(new EntityId(sortedIds[i]), out Entity? unit) && unit.OwnerId == PlayerId)
                {
                    // Rozkaz hráče ruší práci stavitele (těžbu, stavbu) i útok
                    // (pravidlo 4.5a: pohyb bez útoku); náklad si nechá.
                    unit.Gatherer?.ClearTask();
                    unit.Constructor?.ClearTask();
                    unit.Combatant?.ClearOrder();
                    unit.Follow = null;
                    units.Add(unit);
                }
            }

            MoveOrderPlanner.Issue(world, units, Target);
        }

        private bool IsOwnUnit(World world, EntityId id)
        {
            return world.TryGetEntity(id, out Entity? unit) && unit.OwnerId == PlayerId;
        }
    }
}
