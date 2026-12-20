namespace Rts.Game.Logic
{
    /// <summary>Převod id typu terénu z <c>movement.json</c> na <see cref="TerrainLook"/>.</summary>
    /// <remarks>
    /// PROVIZORNÍ: vazba podle id je jen v prezentaci. Nový typ terénu
    /// (např. „bažina“) se zatím kreslí jako souš; až typů přibude, patří
    /// vzhled do dat prezentace (vedle <c>surfaces.json</c>).
    /// </remarks>
    public static class TerrainLooks
    {
        /// <summary>Vzhled terénu podle jeho id.</summary>
        public static TerrainLook FromTerrainId(string terrainId) => terrainId switch
        {
            "blocked" => TerrainLook.Blocked,
            "shallow_water" => TerrainLook.ShallowWater,
            "deep_water" => TerrainLook.DeepWater,
            _ => TerrainLook.Ground,
        };
    }
}
