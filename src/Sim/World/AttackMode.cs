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

        /// <summary>
        /// Seslání aktivní schopnosti na cíl (úkol 5.2, <see cref="Commands.UseAbilityCommand"/>):
        /// jednotka jde k cíli jako při útoku na příkaz, a jakmile je v dosahu schopnosti,
        /// sešle ji (<see cref="Combatant.PendingAbility"/>) a přestane útočit. Ztratí-li
        /// cíl, seslání se zruší (PROVIZORNÍ).
        /// </summary>
        Ability = 3,

        /// <summary>
        /// Útok během útoku za pohybu (úkol 5.3, <see cref="Commands.AttackMoveCommand"/>):
        /// jednotka cíl zpozorovala cestou. Pronásleduje ho jen do
        /// <see cref="Data.CombatRules.AttackMoveChaseDistance"/> od místa zpozorování
        /// (<see cref="Combatant.Guard"/>). Po zničení či ztrátě cíle zkusí další v limitu,
        /// jinak pokračuje k cíli rozkazu (<see cref="Combatant.AttackMoveGoal"/>).
        /// </summary>
        AttackMove = 4,
    }
}
