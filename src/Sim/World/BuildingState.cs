namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Stav budovy (úkol 4.3). Hodnoty se zapisují do snapshotu – nové stavy
    /// přidávej na konec.
    /// </summary>
    public enum BuildingState : byte
    {
        /// <summary>
        /// Základy: stavba je zahájená (suroviny odečtené), ale na ploše ještě
        /// stojí vlastní či spojenecké jednotky, které z ní odcházejí. Základy
        /// zatím NEBLOKUJÍ pohyb (jednotky by v překážce uvízly) – plocha se
        /// zablokuje, až je prázdná.
        /// </summary>
        Foundation = 0,

        /// <summary>Ve stavbě: blokuje dlaždice, stavitelé u ní přidávají průběh.</summary>
        UnderConstruction = 1,

        /// <summary>Hotová budova (slouží jako sklad, později vyrábí).</summary>
        Complete = 2,
    }
}
