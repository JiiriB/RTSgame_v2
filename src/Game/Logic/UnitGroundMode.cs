namespace Rts.Game.Logic
{
    /// <summary>Jak se jednotka drží terénu při kreslení (úkol 6.5a).</summary>
    public enum UnitGroundMode
    {
        /// <summary>Stojí na zemi; v mělké vodě na dně (brodí se).</summary>
        Walk,

        /// <summary>
        /// Brodí se v mělké i hluboké vodě, v obou stejně hluboko (hybridní jednotka,
        /// rozhodnuto 12/2026). Jen vzhled – rychlost určuje <c>movement.json</c>.
        /// </summary>
        Wade,

        /// <summary>Drží se na hladině (loď).</summary>
        Float,

        /// <summary>Letí v pevné výšce nad povrchem.</summary>
        Fly,
    }
}
