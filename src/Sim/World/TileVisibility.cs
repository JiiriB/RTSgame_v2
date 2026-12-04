namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Stav dlaždice z pohledu týmu (CLAUDE.md, „Mlha války a znalost týmu“).
    /// </summary>
    public enum TileVisibility
    {
        /// <summary>Tým dlaždici nikdy neviděl. Zná jen statickou vrstvu (terén).</summary>
        Unexplored,

        /// <summary>Dlaždice byla vidět, teď není – platí „naposledy viděný stav“.</summary>
        Explored,

        /// <summary>Dlaždice je v dohledu některé jednotky (později budovy) týmu.</summary>
        Visible,
    }
}
