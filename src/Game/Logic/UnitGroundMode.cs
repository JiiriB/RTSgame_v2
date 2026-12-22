namespace Rts.Game.Logic
{
    /// <summary>Jak se jednotka drží terénu při kreslení (úkol 6.5a).</summary>
    public enum UnitGroundMode
    {
        /// <summary>Stojí na zemi; v mělké vodě na dně (brodí se).</summary>
        Walk,

        /// <summary>Drží se na hladině (loď, hybridní jednotka), na souši stojí.</summary>
        Float,

        /// <summary>Letí v pevné výšce nad povrchem.</summary>
        Fly,
    }
}
