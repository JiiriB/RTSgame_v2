using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Pravidla souboje z <c>data/combat.json</c>: typy útoku, typy brnění,
    /// tabulka násobitelů (typ útoku × typ brnění, v procentech)
    /// a minimální poškození.
    /// </summary>
    /// <remarks>
    /// Výsledné poškození (CLAUDE.md, sekce 4; přesný vzorec je PROVIZORNÍ
    /// a implementuje se v úkolu 5.1):
    /// <c>max(MinimumDamage, damage × násobitel / 100 − armor)</c>.
    /// Násobitele jsou celá procenta – žádná desetinná čísla.
    /// </remarks>
    public sealed class CombatRules
    {
        private readonly Dictionary<string, int> multipliers;

        private CombatRules(
            IReadOnlyList<CombatTypeDef> attackTypes,
            IReadOnlyList<CombatTypeDef> armorTypes,
            Dictionary<string, int> multipliers,
            int minimumDamage)
        {
            AttackTypes = attackTypes;
            ArmorTypes = armorTypes;
            this.multipliers = multipliers;
            MinimumDamage = minimumDamage;
        }

        /// <summary>Typy útoku v pořadí ze souboru.</summary>
        public IReadOnlyList<CombatTypeDef> AttackTypes { get; }

        /// <summary>Typy brnění v pořadí ze souboru.</summary>
        public IReadOnlyList<CombatTypeDef> ArmorTypes { get; }

        /// <summary>Nejmenší poškození, které útok způsobí (i proti silnému brnění).</summary>
        public int MinimumDamage { get; }

        /// <summary>
        /// Násobitel poškození v procentech (100 = beze změny, 50 = poloviční).
        /// </summary>
        /// <exception cref="KeyNotFoundException">Pro neznámý typ útoku nebo brnění.</exception>
        public int GetMultiplierPercent(string attackType, string armorType)
        {
            return multipliers.TryGetValue(Key(attackType, armorType), out int percent)
                ? percent
                : throw new KeyNotFoundException("Neznámá kombinace útoku a brnění: " + attackType + " × " + armorType + ".");
        }

        /// <summary>True, pokud typ útoku existuje.</summary>
        public bool HasAttackType(string id) => Contains(AttackTypes, id);

        /// <summary>True, pokud typ brnění existuje.</summary>
        public bool HasArmorType(string id) => Contains(ArmorTypes, id);

        /// <summary>
        /// Přečte celý <c>combat.json</c> a ověří, že tabulka násobitelů je
        /// ÚPLNÁ: pro každý typ útoku řádek, v každém řádku každý typ brnění.
        /// Chybějící buňka by v boji vedla k pádu nebo k tichému „100 %“.
        /// </summary>
        internal static CombatRules Parse(JsonObjectReader reader)
        {
            int minimumDamage = reader.ReadInt("minimum_damage", 0, DataLimits.MaxCombatValue);
            List<CombatTypeDef> attackTypes = ParseTypes(reader, "attack_types");
            List<CombatTypeDef> armorTypes = ParseTypes(reader, "armor_types");

            var multipliers = new Dictionary<string, int>(StringComparer.Ordinal);
            var rowsSeen = new HashSet<string>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, JsonObjectReader> row in reader.ReadObjectMap("multipliers_percent"))
            {
                rowsSeen.Add(row.Key);
                if (!Contains(attackTypes, row.Key))
                {
                    reader.AddError("multipliers_percent", "řádek \"" + row.Key + "\" není mezi attack_types.");
                }

                var columnsSeen = new HashSet<string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> cell in row.Value.ReadAllAsIntMap(0, DataLimits.MaxPercent))
                {
                    columnsSeen.Add(cell.Key);
                    if (!Contains(armorTypes, cell.Key))
                    {
                        row.Value.AddError(cell.Key, "není mezi armor_types.");
                    }

                    multipliers[Key(row.Key, cell.Key)] = cell.Value;
                }

                foreach (CombatTypeDef armor in armorTypes)
                {
                    if (!columnsSeen.Contains(armor.Id))
                    {
                        row.Value.AddError(armor.Id, "chybí násobitel pro brnění \"" + armor.Id + "\".");
                    }
                }
            }

            foreach (CombatTypeDef attack in attackTypes)
            {
                if (!rowsSeen.Contains(attack.Id))
                {
                    reader.AddError("multipliers_percent", "chybí řádek pro typ útoku \"" + attack.Id + "\".");
                }
            }

            reader.EnsureNoUnknownKeys();
            return new CombatRules(attackTypes, armorTypes, multipliers, minimumDamage);
        }

        private static List<CombatTypeDef> ParseTypes(JsonObjectReader reader, string key)
        {
            var types = new List<CombatTypeDef>();
            foreach (JsonObjectReader item in reader.ReadObjectList(key))
            {
                CombatTypeDef type = CombatTypeDef.Parse(item);
                if (Contains(types, type.Id))
                {
                    reader.AddError(key, "typ \"" + type.Id + "\" je uveden dvakrát.");
                    continue;
                }

                types.Add(type);
            }

            if (types.Count == 0)
            {
                reader.AddError(key, "seznam nesmí být prázdný.");
            }

            return types;
        }

        private static bool Contains(IReadOnlyList<CombatTypeDef> types, string id)
        {
            foreach (CombatTypeDef type in types)
            {
                if (string.Equals(type.Id, id, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Klíč buňky tabulky. Znak „|“ v id být nemůže, takže je jednoznačný.</summary>
        private static string Key(string attackType, string armorType) => attackType + "|" + armorType;
    }
}
