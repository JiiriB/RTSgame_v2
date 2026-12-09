namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Fáze práce stavitele při stavbě (<see cref="Constructor"/>, úkol 4.3).
    /// Hodnoty se zapisují do snapshotu – nové fáze přidávej na konec.
    /// </summary>
    public enum ConstructPhase : byte
    {
        /// <summary>Nestaví.</summary>
        Idle = 0,

        /// <summary>Jde na místo stavby (stavba ještě nemusí být zahájená).</summary>
        ToSite = 1,

        /// <summary>Stojí u zahájené stavby a staví (drží jedno z míst <see cref="World.MaxBuildersPerSite"/>).</summary>
        Building = 2,

        /// <summary>
        /// Čeká u zahájené stavby, protože na ní už staví nejvíc stavitelů
        /// (úkol 4.5). Je to stojící jednotka – uhýbá spojencům (3.4). Když
        /// se místo uvolní, nastoupí nejbližší čekající.
        /// </summary>
        Waiting = 3,
    }
}
