using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Jeden obecný efekt schopnosti. Které pole je povinné, závisí na <see cref="Type"/>:
    /// <list type="table">
    /// <item><term>damage</term><description><c>amount</c>, <c>damage_type</c>, nepovinně <c>radius</c></description></item>
    /// <item><term>heal</term><description><c>amount</c>, nepovinně <c>radius</c> a <c>interval</c></description></item>
    /// <item><term>buff / debuff</term><description><c>stat</c>, <c>percent</c>, <c>duration</c>, nepovinně <c>radius</c></description></item>
    /// <item><term>summon</term><description><c>unit</c>, <c>count</c>, <c>duration</c> (0 = trvale)</description></item>
    /// <item><term>evade</term><description><c>chance_percent</c></description></item>
    /// </list>
    /// Pole, které daný druh nepoužívá, je chyba (neznámé pole).
    /// </summary>
    /// <remarks>
    /// Úkol 5.2 doplnil <c>interval</c> u léčení (aura léčí po dávkách) a efekt <c>evade</c>.
    /// Jedna třída se všemi poli (místo podtřídy pro každý druh) je záměrně
    /// jednoduchá – data jsou plochá a snadno se ukládají.
    /// </remarks>
    public sealed class AbilityEffectDef
    {
        /// <summary>Převod textu v datech na <see cref="AbilityEffectType"/>.</summary>
        private static readonly KeyValuePair<string, AbilityEffectType>[] TypeNames =
        {
            new KeyValuePair<string, AbilityEffectType>("damage", AbilityEffectType.Damage),
            new KeyValuePair<string, AbilityEffectType>("heal", AbilityEffectType.Heal),
            new KeyValuePair<string, AbilityEffectType>("buff", AbilityEffectType.Buff),
            new KeyValuePair<string, AbilityEffectType>("debuff", AbilityEffectType.Debuff),
            new KeyValuePair<string, AbilityEffectType>("summon", AbilityEffectType.Summon),
            new KeyValuePair<string, AbilityEffectType>("evade", AbilityEffectType.Evade),
        };

        /// <summary>Převod textu v datech na <see cref="StatType"/>.</summary>
        private static readonly KeyValuePair<string, StatType>[] StatNames =
        {
            new KeyValuePair<string, StatType>("move_speed", StatType.MoveSpeed),
            new KeyValuePair<string, StatType>("damage", StatType.Damage),
            new KeyValuePair<string, StatType>("armor", StatType.Armor),
            new KeyValuePair<string, StatType>("attack_cooldown", StatType.AttackCooldown),
            new KeyValuePair<string, StatType>("hp_regen", StatType.HpRegen),
        };

        /// <summary>Nejvyšší šance (100 % = útok mine vždy).</summary>
        private const int MaxChancePercent = 100;

        /// <summary>Druh efektu.</summary>
        public AbilityEffectType Type { get; init; }

        /// <summary>Množství poškození / léčení (damage, heal).</summary>
        public int Amount { get; init; }

        /// <summary>Typ útoku poškození (damage) – odkaz do <c>combat.json</c>.</summary>
        public string? DamageType { get; init; }

        /// <summary>Poloměr účinku v dlaždicích; 0 = jen jeden cíl.</summary>
        public Fix Radius { get; init; }

        /// <summary>Měněná vlastnost (buff, debuff).</summary>
        public StatType Stat { get; init; }

        /// <summary>Změna vlastnosti v procentech, např. 20 = o 20 % (buff, debuff).</summary>
        public int Percent { get; init; }

        /// <summary>Trvání v krocích (buff, debuff; u summon 0 = trvale).</summary>
        public int Duration { get; init; }

        /// <summary>Id vyvolané jednotky (summon).</summary>
        public string? SummonUnit { get; init; }

        /// <summary>Počet vyvolaných jednotek (summon).</summary>
        public int Count { get; init; }

        /// <summary>
        /// Po kolika krocích se léčení opakuje (heal, nepovinné; 0 = jednou). Aura
        /// „1 HP za sekundu“ = <c>amount</c> 1, <c>interval</c> 10 – celočíselně,
        /// bez zlomků životů (úkol 5.2).
        /// </summary>
        public int Interval { get; init; }

        /// <summary>Šance v procentech, že běžný útok mine (evade, 1–100).</summary>
        public int ChancePercent { get; init; }

        /// <summary>Přečte jeden efekt ze seznamu <c>effects</c>.</summary>
        internal static AbilityEffectDef Parse(JsonObjectReader reader)
        {
            AbilityEffectType type = reader.ReadEnum("type", TypeNames);
            AbilityEffectDef effect;

            switch (type)
            {
                case AbilityEffectType.Damage:
                    effect = new AbilityEffectDef
                    {
                        Type = type,
                        Amount = reader.ReadInt("amount", 1, DataLimits.MaxCombatValue),
                        DamageType = reader.ReadId("damage_type"),
                        Radius = ReadRadius(reader),
                    };
                    break;

                case AbilityEffectType.Heal:
                    effect = new AbilityEffectDef
                    {
                        Type = type,
                        Amount = reader.ReadInt("amount", 1, DataLimits.MaxHitPoints),
                        Radius = ReadRadius(reader),
                        Interval = reader.Has("interval") ? reader.ReadInt("interval", 1, DataLimits.MaxDurationTicks) : 0,
                    };
                    break;

                case AbilityEffectType.Buff:
                case AbilityEffectType.Debuff:
                    effect = new AbilityEffectDef
                    {
                        Type = type,
                        Stat = reader.ReadEnum("stat", StatNames),
                        Percent = reader.ReadInt("percent", 1, DataLimits.MaxPercent),
                        Duration = reader.ReadInt("duration", 1, DataLimits.MaxDurationTicks),
                        Radius = ReadRadius(reader),
                    };
                    break;

                case AbilityEffectType.Evade:
                    effect = new AbilityEffectDef
                    {
                        Type = type,
                        ChancePercent = reader.ReadInt("chance_percent", 1, MaxChancePercent),
                    };
                    break;

                default:
                    effect = new AbilityEffectDef
                    {
                        Type = type,
                        SummonUnit = reader.ReadId("unit"),
                        Count = reader.ReadInt("count", 1, DataLimits.MaxSummonCount),
                        Duration = reader.ReadInt("duration", 0, DataLimits.MaxDurationTicks),
                    };
                    break;
            }

            reader.EnsureNoUnknownKeys();
            return effect;
        }

        private static Fix ReadRadius(JsonObjectReader reader)
        {
            return reader.ReadOptionalFix("radius", Fix.Zero, Fix.Zero, DataLimits.MaxDistance);
        }
    }
}
