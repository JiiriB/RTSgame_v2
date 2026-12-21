namespace Rts.Game.Logic
{
    /// <summary>
    /// Stav populace hráče vůči limitu (úkol 6.3) – určuje barvu textu v liště.
    /// </summary>
    public enum PopulationState
    {
        /// <summary>Pod limitem – hráč může vyrábět (bílý text).</summary>
        BelowLimit,

        /// <summary>Přesně na limitu – další jednotku nevyrobí (žlutý text).</summary>
        AtLimit,

        /// <summary>
        /// Nad limitem – např. po převzetí jednotek odcházejícího spoluhráče
        /// (CLAUDE.md, „Odchod hráče“); nevyrábí, dokud neklesne pod limit (červený text).
        /// </summary>
        OverLimit,
    }
}
