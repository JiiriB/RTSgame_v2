using System;
using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Pravidla souboje z <c>data/combat.json</c>: typy útoku, typy brnění,
    /// tabulka násobitelů (typ útoku × typ brnění, v procentech)
    /// a minimální poškození.
    /// </summary>
    /// <remarks>
    /// Výsledné poškození (CLAUDE.md, sekce 4; přesný vzorec je PROVIZORNÍ):
    /// <c>max(MinimumDamage, damage × násobitel / 100 − armor)</c>, viz
    /// <see cref="ComputeDamage"/>. Násobitele jsou celá procenta – žádná
    /// desetinná čísla. Navíc nastavení souboje z úkolu 5.1 (životy stavby,
    /// pronásledování).
    /// </remarks>
    public sealed class CombatRules
    {
        /// <summary>Výchozí <c>construction_start_hp_percent</c>, když v souboru chybí (rozhodnuto 12/2026: 10 %).</summary>
        private const int DefaultConstructionStartHpPercent = 10;

        /// <summary>Výchozí <c>starting_mana_percent</c>, když v souboru chybí (rozhodnuto 12/2026: 50 %).</summary>
        private const int DefaultStartingManaPercent = 50;

        /// <summary>Výchozí <c>chase.auto_distance_tiles</c> (PROVIZORNÍ).</summary>
        private const int DefaultAutoChaseTiles = 8;

        /// <summary>Výchozí <c>chase.attack_move_distance_tiles</c> (PROVIZORNÍ, úkol 5.3).</summary>
        private const int DefaultAttackMoveChaseTiles = 8;

        /// <summary>Výchozí <c>chase.repath_interval_ticks</c> (1 s).</summary>
        private const int DefaultRepathIntervalTicks = 10;

        /// <summary>Horní mez limitu pronásledování v dlaždicích – pojistka proti nesmyslu v datech.</summary>
        private const int MaxChaseTiles = 256;

        /// <summary>Horní mez intervalu přeplánování (1 minuta).</summary>
        private const int MaxRepathIntervalTicks = 600;

        /// <summary>Procenta: 100 = beze změny.</summary>
        private const int PercentBase = 100;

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

        /// <summary>
        /// Životy budovy v procentech <c>max_hp</c> ve chvíli, kdy stavba zablokuje
        /// plochu (<c>construction_start_hp_percent</c>, úkol 5.1). S průběhem stavby
        /// rostou úměrně odvedené práci až na 100 % (<see cref="GameWorld.Building.CurrentMaxHp"/>).
        /// </summary>
        public int ConstructionStartHpPercent { get; private set; } = DefaultConstructionStartHpPercent;

        /// <summary>
        /// S kolika procenty <c>max_mana</c> jednotka vzniká (<c>starting_mana_percent</c>,
        /// úkol 5.2, rozhodnuto 12/2026: 50 %). Viz <see cref="StartingMana"/>.
        /// </summary>
        public int StartingManaPercent { get; private set; } = DefaultStartingManaPercent;

        /// <summary>
        /// Mana nové jednotky s maximem <paramref name="maxMana"/>:
        /// <c>max_mana × starting_mana_percent / 100</c>, zaokrouhleno DOLŮ na celé číslo
        /// (např. 25 many při 50 % → 12).
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: jen celá čísla. Oba činitelé jsou nezáporné, takže celočíselné
        /// dělení (zaokrouhlení k nule) je tu zaokrouhlení dolů. Nejvyšší mezivýsledek
        /// 1 000 000 × 100 = 10⁸ – počítá se v <c>long</c> pro jistotu.
        /// </remarks>
        public int StartingMana(int maxMana)
        {
            return (int)((long)maxMana * StartingManaPercent / PercentBase);
        }

        /// <summary>
        /// PROVIZORNÍ (<c>chase.auto_distance_tiles</c>, úkol 5.1): jak daleko od
        /// hlídaného místa smí být cíl, který jednotka našla sama (automatický útok).
        /// Dál ho nepronásleduje a vrátí se. Cíl z příkazu hráče limit nemá.
        /// </summary>
        public Fix AutoChaseDistance { get; private set; } = Fix.FromInt(DefaultAutoChaseTiles);

        /// <summary>
        /// PROVIZORNÍ (<c>chase.attack_move_distance_tiles</c>, úkol 5.3): jak daleko smí
        /// jednotka při útoku za pohybu odejít od místa, kde nepřítele zpozorovala (bod
        /// na trase), když ho pronásleduje. Za limitem cíl pustí a pokračuje k cíli rozkazu –
        /// skupina tak kvůli každému nepříteli neopustí hlavní cíl (rozhodnuto 12/2026:
        /// měří se od místa zpozorování, ne od celé trasy).
        /// </summary>
        public Fix AttackMoveChaseDistance { get; private set; } = Fix.FromInt(DefaultAttackMoveChaseTiles);

        /// <summary>
        /// Nejkratší odstup (v krocích) mezi dvěma přeplánováními cesty za cílem,
        /// který se hýbe (<c>chase.repath_interval_ticks</c>). Hledání cesty je
        /// drahé – přepočítávat ho každý krok pro stovky jednotek by bylo zbytečné.
        /// </summary>
        public int RepathIntervalTicks { get; private set; } = DefaultRepathIntervalTicks;

        /// <summary>
        /// Poškození jednoho útoku (PROVIZORNÍ vzorec, CLAUDE.md „Typy útoku a brnění“):
        /// <c>max(MinimumDamage, damage × násobitel / 100 − armor)</c>.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: jen celá čísla. Všechny vstupy jsou nezáporné, takže
        /// celočíselné dělení (zaokrouhlení k nule) je tu zaokrouhlení dolů.
        /// Nejvyšší mezivýsledek: 100 000 × 1 000 = 10⁸ – vejde se do <c>long</c>
        /// i do <c>int</c>, počítá se v <c>long</c> pro jistotu.
        /// </remarks>
        /// <param name="damage">Základní poškození útočníka.</param>
        /// <param name="attackType">Typ útoku útočníka.</param>
        /// <param name="armor">Brnění cíle.</param>
        /// <param name="armorType">Typ brnění cíle.</param>
        /// <returns>Poškození, nejméně <see cref="MinimumDamage"/>.</returns>
        public int ComputeDamage(int damage, string attackType, int armor, string armorType)
        {
            long scaled = (long)damage * GetMultiplierPercent(attackType, armorType) / PercentBase;
            long reduced = scaled - armor;
            return reduced < MinimumDamage ? MinimumDamage : (int)reduced;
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
            int startHpPercent = reader.Has("construction_start_hp_percent")
                ? reader.ReadInt("construction_start_hp_percent", 1, PercentBase)
                : DefaultConstructionStartHpPercent;
            int startManaPercent = reader.Has("starting_mana_percent")
                ? reader.ReadInt("starting_mana_percent", 0, PercentBase)
                : DefaultStartingManaPercent;
            Fix autoChase = Fix.FromInt(DefaultAutoChaseTiles);
            Fix attackMoveChase = Fix.FromInt(DefaultAttackMoveChaseTiles);
            int repathInterval = DefaultRepathIntervalTicks;
            JsonObjectReader? chase = reader.ReadObject("chase");
            if (chase != null)
            {
                autoChase = chase.ReadFix("auto_distance_tiles", Fix.Zero, Fix.FromInt(MaxChaseTiles));
                if (chase.Has("attack_move_distance_tiles"))
                {
                    attackMoveChase = chase.ReadFix("attack_move_distance_tiles", Fix.Zero, Fix.FromInt(MaxChaseTiles));
                }
                repathInterval = chase.ReadInt("repath_interval_ticks", 1, MaxRepathIntervalTicks);
                chase.EnsureNoUnknownKeys();
            }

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
            return new CombatRules(attackTypes, armorTypes, multipliers, minimumDamage)
            {
                ConstructionStartHpPercent = startHpPercent,
                StartingManaPercent = startManaPercent,
                AutoChaseDistance = autoChase,
                AttackMoveChaseDistance = attackMoveChase,
                RepathIntervalTicks = repathInterval,
            };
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
