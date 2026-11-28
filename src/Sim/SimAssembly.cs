namespace Rts.Sim
{
    /// <summary>
    /// Značka knihovny simulace. Slouží jako pevný bod, přes který se
    /// prezentace (Godot) a testy dostanou k sestavení <c>Rts.Sim</c>
    /// (např. <c>typeof(SimAssembly).Assembly</c>), dokud v knihovně nejsou
    /// skutečné herní typy.
    /// </summary>
    public static class SimAssembly
    {
        /// <summary>
        /// Lidsky čitelný název knihovny – prezentace ho vypíše při startu,
        /// čímž ověří, že je odkaz z Godot projektu na simulaci funkční.
        /// </summary>
        public const string Name = "Rts.Sim";
    }
}
