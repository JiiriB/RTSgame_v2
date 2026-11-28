using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „jednotko, jdi na tento bod“.
    /// </summary>
    /// <remarks>
    /// PROVIZORNÍ (do úkolu 3.2): jednotka jde přímočaře, bez hledání cesty
    /// a bez kolizí. Úkol 3.2 doplní cestu (A* / flow field) a výběr více
    /// jednotek najednou.
    /// </remarks>
    public sealed class MoveCommand : Command
    {
        /// <summary>Vytvoří příkaz k přesunu jednotky <paramref name="unitId"/> na <paramref name="target"/>.</summary>
        public MoveCommand(int playerId, int tick, EntityId unitId, FixVec2 target)
            : base(playerId, tick)
        {
            UnitId = unitId;
            Target = target;
        }

        /// <summary>Jednotka, která se má pohnout.</summary>
        public EntityId UnitId { get; }

        /// <summary>Cílový bod v dlaždicích.</summary>
        public FixVec2 Target { get; }

        /// <summary>
        /// Platný, pokud jednotka existuje, patří hráči, který příkaz vydal,
        /// a cíl leží uvnitř světa.
        /// </summary>
        /// <remarks>
        /// Kontrola cíle není jen kosmetika: příkaz může přijít ze sítě
        /// od upraveného klienta. Obří souřadnice by při výpočtu vzdálenosti
        /// přetekla a shodila simulaci všem hráčům.
        /// </remarks>
        public override bool IsValid(World world)
        {
            return world.TryGetEntity(UnitId, out Entity? unit)
                && unit.OwnerId == PlayerId
                && World.IsInsideWorld(Target);
        }

        /// <inheritdoc />
        internal override void Execute(World world)
        {
            world.GetEntity(UnitId).SetMoveTarget(Target);
        }
    }
}
