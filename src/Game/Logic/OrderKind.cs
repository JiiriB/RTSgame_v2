namespace Rts.Game.Logic
{
    /// <summary>
    /// Druh rozkazu z pravého tlačítka – určuje barvu značky odezvy
    /// (hráč hned vidí, co klik udělal, i když se jednotka pohne o krok později).
    /// </summary>
    public enum OrderKind
    {
        /// <summary>Žádný rozkaz (nic vybráno, cizí výběr).</summary>
        None,

        /// <summary>Pohyb na místo.</summary>
        Move,

        /// <summary>Útok na cíl.</summary>
        Attack,

        /// <summary>Útok za pohybu (A + levé tlačítko).</summary>
        AttackMove,

        /// <summary>Těžba ložiska.</summary>
        Gather,

        /// <summary>Stavba nebo pokračování ve stavbě.</summary>
        Build,

        /// <summary>Následování spřátelené jednotky.</summary>
        Follow,

        /// <summary>Bod shromáždění budovy.</summary>
        Rally,

        /// <summary>Seslání schopnosti na cíl (6.4).</summary>
        Ability,
    }
}
