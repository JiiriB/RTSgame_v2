using System;
using Rts.Sim.Data;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Zástupný portrét (úkol 6.4): čtverec v barvě typu z <c>visual</c>, rámeček
    /// v barvě hráče a iniciály názvu. Až budou modely, nahradí ho obrázek –
    /// zobrazení se pak změní jen v uzlu, popis portrétu zůstane.
    /// </summary>
    public readonly struct Portrait
    {
        /// <summary>Barva schopnosti typu „aktivní“ (modrá).</summary>
        public static readonly RgbColor ActiveAbilityColor = new RgbColor(0.25f, 0.45f, 0.9f);

        /// <summary>Barva schopnosti typu „pasivní“ (šedá).</summary>
        public static readonly RgbColor PassiveAbilityColor = new RgbColor(0.5f, 0.5f, 0.55f);

        /// <summary>Barva schopnosti typu „aura“ (zelená).</summary>
        public static readonly RgbColor AuraAbilityColor = new RgbColor(0.3f, 0.7f, 0.35f);

        /// <summary>Barva, když typ nemá platnou barvu v datech.</summary>
        private static readonly RgbColor FallbackColor = new RgbColor(0.5f, 0.5f, 0.5f);

        /// <summary>Vytvoří portrét.</summary>
        public Portrait(RgbColor body, RgbColor frame, string initials)
        {
            Body = body;
            Frame = frame;
            Initials = initials;
        }

        /// <summary>Barva plochy (typ jednotky / budovy).</summary>
        public RgbColor Body { get; }

        /// <summary>Barva rámečku (hráč, u schopnosti stejná jako plocha).</summary>
        public RgbColor Frame { get; }

        /// <summary>Zkratka na portrétu: <c>visual.label</c> z dat (např. „Stř“), jinak iniciály názvu.</summary>
        public string Initials { get; }

        /// <summary>Portrét jednotky hráče <paramref name="ownerId"/>.</summary>
        public static Portrait ForUnit(UnitDef type, int ownerId) =>
            new Portrait(RgbColor.FromHex(type.Visual.Color, FallbackColor), PlayerPalette.Get(ownerId), LabelOf(type.Visual, type.Name));

        /// <summary>Portrét budovy hráče <paramref name="ownerId"/>.</summary>
        public static Portrait ForBuilding(BuildingDef type, int ownerId) =>
            new Portrait(RgbColor.FromHex(type.Visual.Color, FallbackColor), PlayerPalette.Get(ownerId), LabelOf(type.Visual, type.Name));

        /// <summary>Ikona schopnosti: barva podle druhu (aktivní / pasivní / aura).</summary>
        public static Portrait ForAbility(AbilityDef ability)
        {
            RgbColor color = ability.Type switch
            {
                AbilityType.Passive => PassiveAbilityColor,
                AbilityType.Aura => AuraAbilityColor,
                _ => ActiveAbilityColor,
            };
            return new Portrait(color, color, InitialsOf(ability.Name));
        }

        /// <summary>Zkratka z dat (<c>visual.label</c>), jinak iniciály názvu.</summary>
        public static string LabelOf(VisualDef visual, string name) => visual.Label ?? InitialsOf(name);

        /// <summary>
        /// Iniciály (záloha, když data zkratku nemají): první písmena prvních dvou slov velkými písmeny („Elfí střelec“ → „ES“),
        /// u jednoho slova jeho první dvě písmena („Kasárna“ → „Ka“). Prázdný název → „?“.
        /// </summary>
        public static string InitialsOf(string name)
        {
            string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                return "?";
            }

            if (words.Length == 1)
            {
                string word = words[0];
                return word.Length == 1 ? word.ToUpperInvariant() : char.ToUpperInvariant(word[0]) + word.Substring(1, 1);
            }

            return string.Concat(char.ToUpperInvariant(words[0][0]), char.ToUpperInvariant(words[1][0]));
        }
    }
}
