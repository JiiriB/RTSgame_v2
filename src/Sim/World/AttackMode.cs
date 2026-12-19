namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Proč jednotka útočí (<see cref="Combatant.Mode"/>, úkol 5.1).
    /// Hodnoty se zapisují do snapshotu – nové přidávej na konec.
    /// </summary>
    public enum AttackMode : byte
    {
        /// <summary>Neútočí (může si ale sama najít cíl, je-li bojová a stojí).</summary>
        None = 0,

        /// <summary>
        /// Útok na příkaz hráče (<see cref="Commands.AttackCommand"/>): cíl pronásleduje
        /// bez limitu vzdálenosti, dokud cíl nezemře, nezmizí z dohledu, nebo hráč
        /// nedá jiný příkaz.
        /// </summary>
        Commanded = 1,

        /// <summary>
        /// Automatický útok: stojící jednotka si cíl našla sama. Pronásleduje ho jen
        /// do vzdálenosti <see cref="Data.CombatRules.AutoChaseDistance"/> od hlídaného
        /// místa (<see cref="Combatant.Guard"/>), pak se tam vrátí.
        /// </summary>
        Auto = 2,
    }
}
