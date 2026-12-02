namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Režim tvrdých kolizí (<see cref="UnitBlocking"/>): které jednotky jsou
    /// překážkou a odkud se čtou jejich pozice.
    /// </summary>
    internal enum BlockingMode
    {
        /// <summary>Všechny jednotky ve stejné vrstvě, aktuální pozice (řízení, uhýbání).</summary>
        AllUnitsCurrent,

        /// <summary>
        /// Návrat na stanoviště: jednotky, které jdou, nebo samy uhnuly a ještě
        /// čekají na procházející (<see cref="NavigationRuntime.ReturnWaiting"/>);
        /// aktuální pozice. Ostatní jednotky překážkou nejsou (měkký návrat –
        /// krátký malý překryv vyřeší odpuzování, CLAUDE.md to povoluje).
        /// </summary>
        ReturnHome,
    }
}
