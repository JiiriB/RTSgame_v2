namespace Rts.Sim.Data
{
    /// <summary>
    /// Parametry kontroly férovosti startů (sekce <c>start_fairness</c>
    /// v <c>deposits.json</c>, CLAUDE.md „Mapa a férovost“): v jakém okruhu
    /// kolem startu se sčítají suroviny a jaký rozdíl mezi starty je ještě v pořádku.
    /// </summary>
    /// <remarks>
    /// Hodnoty jsou PROVIZORNÍ – CLAUDE.md říká jen „nastavené procento“.
    /// Okruh 30 dlaždic pokryje celou základnu (startovní sadu), ale ne sporná
    /// ložiska u středu mapy.
    /// </remarks>
    public sealed class StartFairnessRule
    {
        /// <summary>Největší povolený okruh (pojistka proti překlepu).</summary>
        public const int MaxRadiusTiles = 256;

        /// <summary>Vytvoří pravidlo.</summary>
        public StartFairnessRule(int radiusTiles, int tolerancePercent)
        {
            RadiusTiles = radiusTiles;
            TolerancePercent = tolerancePercent;
        }

        /// <summary>
        /// Poloměr okruhu kolem startu v dlaždicích. Ložisko do okruhu patří,
        /// když jeho STŘED leží nejvýš tak daleko od středu startovní dlaždice.
        /// </summary>
        public int RadiusTiles { get; }

        /// <summary>
        /// Povolený rozdíl v procentech: varování, když se zásoba jedné suroviny
        /// u nejbohatšího a nejchudšího startu liší o víc než tolik procent
        /// zásoby nejbohatšího startu.
        /// </summary>
        public int TolerancePercent { get; }

        /// <summary>Přečte sekci <c>start_fairness</c>.</summary>
        internal static StartFairnessRule Parse(JsonObjectReader reader)
        {
            var rule = new StartFairnessRule(
                reader.ReadInt("radius_tiles", 1, MaxRadiusTiles),
                reader.ReadInt("tolerance_percent", 0, 100));
            reader.EnsureNoUnknownKeys();
            return rule;
        }
    }
}
