namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Proč stavbu nejde zadat nebo zahájit (úkol 4.3). Hráč dostane
    /// odpovídající text (<see cref="BuildProblemText"/>).
    /// </summary>
    public enum BuildProblem
    {
        /// <summary>Vše v pořádku.</summary>
        None = 0,

        /// <summary>Ve výběru není vlastní stavitel, který tuto budovu umí postavit (<c>can_build</c>).</summary>
        NoBuilder,

        /// <summary>Budova by přesahovala mapu.</summary>
        OutsideMap,

        /// <summary>Některá dlaždice plochy má terén, na kterém budova stát nesmí (<c>allowed_terrain</c>).</summary>
        ForbiddenTerrain,

        /// <summary>Plocha se překrývá s ložiskem nebo budovou (jak je zná tým; při zahájení skutečnost).</summary>
        Occupied,

        /// <summary>Na ploše stojí nepřátelská jednotka (kontrola při zahájení stavby).</summary>
        EnemyOnSite,

        /// <summary>Hráč nemá dost surovin na cenu budovy.</summary>
        NotEnoughResources,

        /// <summary>Stavba, ve které se má pokračovat, neexistuje, není vlastní nebo je hotová.</summary>
        NoSite,
    }
}
