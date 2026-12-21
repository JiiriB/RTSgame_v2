using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Z čího pohledu se svět kreslí: místní hráč a tým, jehož mlhu války
    /// prezentace ukazuje (ladicí panel F3 ji umí přepnout na jiný tým nebo vypnout).
    /// </summary>
    /// <remarks>
    /// Prezentace smí ukázat jen to, co tým ví – stejně jako simulace dává hledání
    /// cesty jen znalost týmu (CLAUDE.md, „Mlha války a znalost týmu“). Nepřátelská
    /// jednotka je vidět jen v dohledu, nepřátelská budova a ložisko tak, jak je tým
    /// naposledy viděl.
    /// </remarks>
    public sealed class ViewerPerspective
    {
        /// <summary>Hodnota <see cref="FogTeam"/> pro „bez mlhy“ – vše, jak to skutečně je (ladění, pozorovatel).</summary>
        public const int NoFog = -1;

        /// <summary>Vytvoří pohled místního hráče s mlhou jeho týmu.</summary>
        public ViewerPerspective(int localPlayerId, int fogTeam)
        {
            LocalPlayerId = localPlayerId;
            FogTeam = fogTeam;
        }

        /// <summary>Hráč, který u tohoto počítače hraje (jeho kamera, jeho start).</summary>
        public int LocalPlayerId { get; }

        /// <summary>Tým, jehož mlha a znalost se ukazuje, nebo <see cref="NoFog"/>.</summary>
        public int FogTeam { get; set; }

        /// <summary>True, když se ukazuje skutečný stav bez mlhy.</summary>
        public bool ShowsEverything => FogTeam == NoFog;

        /// <summary>
        /// Má se jednotka kreslit? Vlastní a spojenecké vždy, nepřátelské jen
        /// na dlaždici, kterou tým právě vidí.
        /// </summary>
        public bool IsUnitVisible(World world, Entity entity)
        {
            if (ShowsEverything || world.TeamOf(entity.OwnerId) == FogTeam)
            {
                return true;
            }

            TileCoord tile = TileCoord.FromPosition(entity.Position);
            return world.Map.IsInside(tile) && world.Fog.GetVisibility(FogTeam, tile) == TileVisibility.Visible;
        }

        /// <summary>
        /// Zná pohled AKTUÁLNÍ stav budovy? Vlastní a spojenecké vždy, nepřátelskou
        /// jen v dohledu – jinak platí „naposledy viděný stav“ ze znalosti týmu a
        /// prezentace nesmí ukázat víc (průběh stavby, životy, frontu výroby).
        /// Sdílí ho kreslení budov (<see cref="StaticObjectCollector"/>) i panel výběru (6.4).
        /// </summary>
        public bool KnowsBuildingLive(World world, Building building)
        {
            return ShowsEverything
                || world.TeamOf(building.OwnerId) == FogTeam
                || world.Fog.GetVisibility(FogTeam, building.ViewTile) == TileVisibility.Visible;
        }
    }
}
