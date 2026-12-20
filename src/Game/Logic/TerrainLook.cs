namespace Rts.Game.Logic
{
    /// <summary>
    /// Jak se kreslí typ terénu herní vrstvy: běžná zem (jen povrch z grafické
    /// vrstvy), skály, mělká nebo hluboká voda.
    /// </summary>
    public enum TerrainLook : byte
    {
        /// <summary>Souš – vzhled určuje jen povrch (tráva, poušť…).</summary>
        Ground = 0,

        /// <summary>Neprůchozí terén – ztmavený a šrafovaný.</summary>
        Blocked = 1,

        /// <summary>Mělká voda – světlá, průhledná.</summary>
        ShallowWater = 2,

        /// <summary>Hluboká voda – tmavá.</summary>
        DeepWater = 3,
    }
}
