using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Ladicí příkaz: změní limit populace zápasu (pro VŠECHNY hráče – limit je pravidlo
    /// zápasu). Limit pod aktuální populací je povolený: jednotky zůstanou, jen nejde vyrábět.
    /// </summary>
    public sealed class DebugSetPopulationLimitCommand : DebugCommand
    {
        /// <summary>Vytvoří příkaz.</summary>
        public DebugSetPopulationLimitCommand(int playerId, int tick, int limit)
            : base(playerId, tick)
        {
            Limit = limit;
        }

        /// <summary>Nový limit.</summary>
        public int Limit { get; }

        /// <summary>Stejné meze jako v datech a snapshotu – jinak by uložená hra nešla načíst.</summary>
        protected override bool AreParametersValid(World world) => Limit >= 1 && Limit <= DataLimits.MaxPopulationLimit;

        /// <inheritdoc/>
        internal override void Execute(World world) => world.PopulationLimit = Limit;
    }
}
