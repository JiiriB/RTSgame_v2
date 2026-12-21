using System;
using System.Globalization;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Převody čísel simulace na text a barvy panelu výběru (úkol 6.4). Float je
    /// v prezentaci povolený – do simulace se nic nevrací.
    /// </summary>
    public static class PanelFormat
    {
        /// <summary>Pruh životů nad touto hranicí je zelený.</summary>
        public const float HealthyFraction = 0.5f;

        /// <summary>Pruh životů nad touto hranicí (a do <see cref="HealthyFraction"/>) je žlutý, pod ní červený.</summary>
        public const float WoundedFraction = 0.25f;

        /// <summary>Zelená – zdravá jednotka.</summary>
        public static readonly RgbColor HealthyColor = new RgbColor(0.3f, 0.8f, 0.3f);

        /// <summary>Žlutá – zraněná.</summary>
        public static readonly RgbColor WoundedColor = new RgbColor(0.95f, 0.8f, 0.2f);

        /// <summary>Červená – těžce zraněná.</summary>
        public static readonly RgbColor CriticalColor = new RgbColor(0.9f, 0.25f, 0.2f);

        /// <summary>
        /// Desetinné číslo na nejvýš jedno desetinné místo s desetinnou čárkou:
        /// 7 → „7“, 1,5 → „1,5“, 0,3 → „0,3“. PROVIZORNÍ: čárka je česká zvyklost,
        /// formát podle jazyka přinese úkol 6.7.
        /// </summary>
        public static string Decimal(Fix value)
        {
            double number = value.Raw / (double)Fix.Scale;
            double rounded = Math.Round(number, 1, MidpointRounding.AwayFromZero);
            return rounded.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
        }

        /// <summary>Rychlost v dlaždicích za sekundu z rychlosti v dlaždicích za krok.</summary>
        public static string SpeedPerSecond(Fix tilesPerTick) => Decimal(tilesPerTick * Simulation.TicksPerSecond);

        /// <summary>Počet kroků na celé sekundy, zaokrouhleno nahoru (zbývá 1 krok = „1 s“).</summary>
        public static int CeilSeconds(int ticks) => (ticks + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;

        /// <summary>
        /// Životy jako celé číslo zaokrouhlené NAHORU: jednotka s 0,3 HP je živá
        /// a nesmí v panelu ukazovat 0.
        /// </summary>
        public static int CeilHp(Fix hp) => (int)((hp.Raw + Fix.Scale - 1) >> Fix.FractionBits);

        /// <summary>Podíl 0–1 (ochrana proti dělení nulou a přetečení přes 1).</summary>
        public static float Fraction(int value, int max) => max <= 0 ? 0f : Math.Clamp((float)value / max, 0f, 1f);

        /// <summary>Barva pruhu životů podle podílu: zelená / žlutá / červená.</summary>
        public static RgbColor HealthColor(float fraction)
        {
            if (fraction > HealthyFraction)
            {
                return HealthyColor;
            }

            return fraction > WoundedFraction ? WoundedColor : CriticalColor;
        }

        /// <summary>
        /// Proč hotová jednotka čeká v budově – text (klíč překladu) ze simulace, nebo
        /// <c>null</c>, když nečeká. Stejné texty jako hláška <c>ProductionBlocked</c>.
        /// </summary>
        public static string? HoldText(ProductionHold hold) => hold switch
        {
            ProductionHold.NoExit => ProductionProblemText.Describe(ProductionProblem.NoExit),
            ProductionHold.PopulationLimit => ProductionProblemText.Describe(ProductionProblem.PopulationLimit),
            _ => null,
        };

        /// <summary>Druh schopnosti jako text (klíč překladu) – do tooltipu.</summary>
        public static string AbilityTypeText(AbilityType type) => type switch
        {
            AbilityType.Passive => "Pasivní",
            AbilityType.Aura => "Aura",
            _ => "Aktivní",
        };
    }
}
