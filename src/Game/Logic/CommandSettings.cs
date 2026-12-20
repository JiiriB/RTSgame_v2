namespace Rts.Game.Logic
{
    /// <summary>
    /// Nastavení cesty příkazů z ovládání do simulace (úkol 6.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Zpoždění příkazů</b> (rozhodnuto 12/2026): příkaz zadaný v kroku T se vykoná
    /// až v kroku T + N, i v singleplayeru. V multiplayeru (deterministický lockstep)
    /// to jinak nejde – příkaz musí po síti dorazit ke všem hráčům dřív, než jeho
    /// krok nastane, jinak by ho každý počítač provedl jindy. Když singleplayer
    /// jde stejnou cestou, nemusí se ovládání pro multiplayer předělávat a chyby
    /// v ní se ukážou hned.
    /// </para>
    /// <para>
    /// PROVIZORNÍ hodnoty; menu nastavení (6.7) a lobby (M.*) je budou měnit.
    /// </para>
    /// </remarks>
    public sealed class CommandSettings
    {
        /// <summary>Zpoždění v singleplayeru: 1 krok = 100 ms.</summary>
        public const int SingleplayerDelayTicks = 1;

        /// <summary>Zpoždění v multiplayeru: 2 kroky = 200 ms (čas na cestu po síti).</summary>
        public const int MultiplayerDelayTicks = 2;

        /// <summary>O kolik kroků později se příkaz vykoná (nejméně 1).</summary>
        public int DelayTicks { get; init; } = SingleplayerDelayTicks;
    }
}
