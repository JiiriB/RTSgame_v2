using System;
using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Definice schopnosti z <c>data/abilities/&lt;id&gt;.json</c>: složení
    /// obecných efektů (<see cref="AbilityEffectDef"/>) s cooldownem, cenou a dosahem.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Formát popisuje <c>data/abilities/README.md</c>. Konkrétní schopnosti ras
    /// navrhne vývojář; úkol 5.2 přinesl systém a tři testovací schopnosti.
    /// </para>
    /// <para>
    /// Které kombinace druhu schopnosti a efektů simulace umí, hlídá
    /// <see cref="GameDataValidator"/> – ostatní data odmítne, aby schopnost
    /// v datech nikdy „tiše nic nedělala“.
    /// </para>
    /// </remarks>
    public sealed class AbilityDef
    {
        /// <summary>Převod textu v datech na <see cref="AbilityType"/>.</summary>
        private static readonly KeyValuePair<string, AbilityType>[] TypeNames =
        {
            new KeyValuePair<string, AbilityType>("active", AbilityType.Active),
            new KeyValuePair<string, AbilityType>("passive", AbilityType.Passive),
            new KeyValuePair<string, AbilityType>("aura", AbilityType.Aura),
        };

        /// <summary>Soubor, ze kterého definice pochází (relativně k <c>data/</c>).</summary>
        public string SourceFile { get; init; } = string.Empty;

        /// <summary>Id schopnosti (= název souboru).</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Popis pro tooltip.</summary>
        public string Description { get; init; } = string.Empty;

        /// <summary>Aktivní / pasivní / aura.</summary>
        public AbilityType Type { get; init; }

        /// <summary>Prodleva mezi použitími v krocích (0 = bez prodlevy).</summary>
        public int Cooldown { get; init; }

        /// <summary>
        /// Cena jednoho použití v maně sesílatele (<c>mana_cost</c>, úkol 5.2).
        /// Odečte se při seslání; jednotka musí mít aspoň tolik many.
        /// </summary>
        public int ManaCost { get; init; }

        /// <summary>Cena jednoho použití v surovinách hráče (může být prázdná); odečte se při seslání.</summary>
        public IReadOnlyList<ResourceAmount> Cost { get; init; } = Array.Empty<ResourceAmount>();

        /// <summary>Dosah v dlaždicích (u aury poloměr působení; 0 = jen na sebe).</summary>
        public Fix Range { get; init; }

        /// <summary>Efekty v pořadí, v jakém se aplikují. Aspoň jeden.</summary>
        public IReadOnlyList<AbilityEffectDef> Effects { get; init; } = Array.Empty<AbilityEffectDef>();

        /// <summary>Přečte schopnost ze souboru; id musí odpovídat názvu souboru.</summary>
        internal static AbilityDef Parse(JsonObjectReader reader, string sourceFile, string expectedId)
        {
            var effects = new List<AbilityEffectDef>();
            var ability = new AbilityDef
            {
                SourceFile = sourceFile,
                Id = reader.ReadId("id"),
                Name = reader.ReadString("name"),
                Description = reader.ReadString("description"),
                Type = reader.ReadEnum("type", TypeNames),
                Cooldown = reader.ReadInt("cooldown", 0, DataLimits.MaxDurationTicks),
                ManaCost = reader.ReadInt("mana_cost", 0, DataLimits.MaxMana),
                Cost = ResourceAmount.ReadCost(reader, "cost"),
                Range = reader.ReadFix("range", Fix.Zero, DataLimits.MaxDistance),
                Effects = effects,
            };

            foreach (JsonObjectReader effect in reader.ReadObjectList("effects"))
            {
                effects.Add(AbilityEffectDef.Parse(effect));
            }

            if (effects.Count == 0 && reader.Has("effects"))
            {
                reader.AddError("effects", "schopnost musí mít aspoň jeden efekt.");
            }

            if (ability.Id.Length > 0 && ability.Id != expectedId)
            {
                reader.AddError("id", "id \"" + ability.Id + "\" neodpovídá názvu souboru \"" + expectedId + ".json\".");
            }

            reader.EnsureNoUnknownKeys();
            return ability;
        }
    }
}
