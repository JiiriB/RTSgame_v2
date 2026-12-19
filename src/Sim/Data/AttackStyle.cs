namespace Rts.Sim.Data
{
    /// <summary>
    /// Styl útoku jednotky (pole <c>attack_style</c> v datech, úkol 5.1).
    /// Spolu se způsobem pohybu určuje, na koho jednotka smí útočit
    /// (CLAUDE.md „Cíle útoku“, <see cref="Systems.Combat.TargetRules"/>).
    /// </summary>
    /// <remarks>
    /// Proč samostatné pole a ne odvození z role: role říká, co jednotka
    /// ve hře DĚLÁ (stavitel, bojovník, střelec), styl útoku jen JAK útočí.
    /// Stavitel má roli <c>builder</c>, ale útočí zblízka; pozdější kouzelník
    /// může mít roli <c>ranged</c> a pozdější jednotky jiné kombinace.
    /// </remarks>
    public enum AttackStyle
    {
        /// <summary><c>melee</c> – útok zblízka.</summary>
        Melee,

        /// <summary><c>ranged</c> – útok na dálku (zatím okamžitý, bez letu projektilu).</summary>
        Ranged,
    }
}
