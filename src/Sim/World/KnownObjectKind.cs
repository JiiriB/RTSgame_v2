namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Druh objektu dynamické vrstvy ve znalosti týmu (<see cref="KnownObject"/>).
    /// Hodnoty se zapisují do snapshotu – nové druhy přidávej na konec.
    /// </summary>
    public enum KnownObjectKind : byte
    {
        /// <summary>Ložisko suroviny.</summary>
        Deposit = 0,

        /// <summary>Budova.</summary>
        Building = 1,
    }
}
