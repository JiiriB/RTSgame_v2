using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „jednotko, zastav“ – zruší aktuální cíl pohybu i rozkaz
    /// (zastavená jednotka se nepočítá jako „dorazivší“ pro pravidlo příchodu).
    /// </summary>
    public sealed class StopCommand : Command
    {
        /// <summary>Vytvoří příkaz k zastavení jednotky <paramref name="unitId"/>.</summary>
        public StopCommand(int playerId, int tick, EntityId unitId)
            : base(playerId, tick)
        {
            UnitId = unitId;
        }

        /// <summary>Jednotka, která má zastavit.</summary>
        public EntityId UnitId { get; }

        /// <summary>Platný, pokud jednotka existuje a patří hráči, který příkaz vydal.</summary>
        public override bool IsValid(World world)
        {
            return world.TryGetEntity(UnitId, out Entity? unit) && unit.OwnerId == PlayerId;
        }

        /// <inheritdoc />
        internal override void Execute(World world)
        {
            Entity unit = world.GetEntity(UnitId);
            unit.Stop();

            // Zastavení ruší i práci stavitele (těžbu, stavbu) a útok; náklad si nechá.
            // Stojící bojová jednotka si pak v dalším kroku může sama najít cíl.
            unit.Gatherer?.ClearTask();
            unit.Constructor?.ClearTask();
            unit.Combatant?.ClearOrder();
            unit.Follow = null;
        }
    }
}
