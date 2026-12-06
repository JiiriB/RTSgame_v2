namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Fáze práce stavitele při těžbě (<see cref="Gatherer"/>, úkol 4.2).
    /// Hodnoty se zapisují do snapshotu – nové fáze přidávej na konec.
    /// </summary>
    public enum GatherPhase : byte
    {
        /// <summary>Netěží (žádný úkol, nebo ho vzdal a čeká na příkaz).</summary>
        Idle = 0,

        /// <summary>Jde na své pracovní místo u ložiska (místo má rezervované).</summary>
        ToDeposit = 1,

        /// <summary>Stojí u ložiska a těží (místo má rezervované).</summary>
        Gathering = 2,

        /// <summary>Nese náklad do skladu.</summary>
        ToStorage = 3,

        /// <summary>Ložisko je plné (<c>max_workers</c>) a jiné volné v dohledu není – čeká, až se uvolní místo.</summary>
        WaitingForSlot = 4,
    }
}
