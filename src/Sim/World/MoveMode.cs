namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Jak se jednotka právě pohybuje k cíli. Je součástí stavu entity
    /// (hash, snapshot), proto má pevné číselné hodnoty.
    /// </summary>
    public enum MoveMode : byte
    {
        /// <summary>Jednotka stojí (nemá cíl pohybu).</summary>
        None = 0,

        /// <summary>Přímý let k cíli bez hledání cesty (způsob pohybu <c>air</c>).</summary>
        Direct = 1,

        /// <summary>
        /// Vlastní cesta z A* uložená v jednotce (<see cref="Entity.Path"/>) –
        /// jednotlivci a malé skupiny.
        /// </summary>
        Path = 2,

        /// <summary>
        /// Společný flow field skupiny (<see cref="Entity.MoveGroupId"/>) –
        /// velké skupiny se stejným cílem.
        /// </summary>
        FlowField = 3,
    }
}
