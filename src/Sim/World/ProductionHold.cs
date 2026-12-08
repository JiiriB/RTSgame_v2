namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Proč hotová jednotka čeká v budově na 100 % (úkol 4.4). Hodnoty se
    /// zapisují do snapshotu – nové přidávej na konec.
    /// </summary>
    /// <remarks>
    /// Je to STAV (hash, snapshot), ne jen výstup: podle změny hodnoty se pozná,
    /// že hláška hráči už odešla – hráč ji dostane jen jednou, ne každý krok,
    /// a to i po uložení a načtení hry.
    /// </remarks>
    public enum ProductionHold : byte
    {
        /// <summary>Výroba nečeká (běží, nebo je fronta prázdná).</summary>
        None = 0,

        /// <summary>Žádná sousední dlaždice budovy není volná – jednotka nemůže vyjít.</summary>
        NoExit = 1,

        /// <summary>Jednotka by překročila limit populace (např. po převzetí jednotek spoluhráče).</summary>
        PopulationLimit = 2,
    }
}
