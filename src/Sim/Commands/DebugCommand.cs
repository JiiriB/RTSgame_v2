using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Základ ladicích příkazů (panel F3): suroviny, jednotka, hláška, limit populace.
    /// Platí jen v zápasu, který je povolil (<see cref="World.DebugCommandsAllowed"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// I ladění mění stav JEN přes Command (CLAUDE.md, sekce 2): vykoná se ve všech
    /// simulacích ve stejném kroku a zapíše se do replaye. Kdyby panel sahal do světa
    /// přímo, rozešel by se replay i druhý klient (desync).
    /// </para>
    /// <para>
    /// Povolení je součást STAVU, ne přepínač v prezentaci: o platnosti příkazu musí
    /// všechny simulace rozhodnout stejně, a upravený klient si tak nemůže podvádění
    /// zapnout sám – ostatní jeho příkaz odmítnou.
    /// </para>
    /// </remarks>
    public abstract class DebugCommand : Command
    {
        /// <summary>Vytvoří ladicí příkaz.</summary>
        protected DebugCommand(int playerId, int tick)
            : base(playerId, tick)
        {
        }

        /// <summary>Platný jen v zápasu s povolenými ladicími příkazy a se správnými parametry.</summary>
        public sealed override bool IsValid(World world)
            => World.IsValidPlayer(PlayerId) && world.DebugCommandsAllowed && AreParametersValid(world);

        /// <summary>Jsou parametry konkrétního příkazu v pořádku? Nic nemění.</summary>
        protected abstract bool AreParametersValid(World world);

        /// <summary>Odmítnutý příkaz: hláška s důvodem.</summary>
        internal sealed override void OnRejected(World world)
        {
            if (World.IsValidPlayer(PlayerId))
            {
                world.Notify(
                    PlayerId,
                    NotificationKind.CommandRejected,
                    world.DebugCommandsAllowed ? "Ladicí příkaz nejde provést." : "Ladicí příkazy nejsou v tomto zápasu povolené.");
            }
        }
    }
}
