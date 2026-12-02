namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Varování validace mapy: mapa se načte a dá se na ní hrát, ale autor
    /// by měl problém opravit (např. úzký průchod, pravidlo C).
    /// </summary>
    /// <remarks>
    /// Na rozdíl od chyby (<see cref="Data.GameDataException"/>) start hry
    /// nezastaví. Není součástí stavu simulace – je to vlastnost statické mapy.
    /// </remarks>
    public sealed class MapWarning
    {
        /// <summary>Vytvoří varování pro dlaždici <paramref name="tile"/>.</summary>
        public MapWarning(TileCoord tile, string message)
        {
            Tile = tile;
            Message = message;
        }

        /// <summary>Místo, kterého se varování týká (pro editor map a výpis).</summary>
        public TileCoord Tile { get; }

        /// <summary>Popis problému česky, včetně pozice.</summary>
        public string Message { get; }

        /// <inheritdoc/>
        public override string ToString() => Message;
    }
}
