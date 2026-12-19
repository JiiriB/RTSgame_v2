using System;
using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Definice typu jednotky z <c>data/races/&lt;rasa&gt;/units/&lt;id&gt;.json</c>.
    /// Pole odpovídají tabulce „Statistiky jednotky“ v CLAUDE.md (sekce 4).
    /// </summary>
    /// <remarks>
    /// Jednotky v datech: časy v KROCÍCH simulace (10 kroků = 1 s), vzdálenosti
    /// v DLAŽDICÍCH, rychlosti „za krok“. Desetinné hodnoty jsou <see cref="Fix"/>.
    /// Objekt je po načtení neměnný – sdílí ho všechny jednotky tohoto typu.
    /// </remarks>
    public sealed class UnitDef
    {
        /// <summary>Pole povolená jen pro roli <c>builder</c>.</summary>
        private static readonly string[] BuilderOnlyKeys = { "gather_rate", "carry_capacity", "can_build", "can_gather" };

        /// <summary>Převod textu v datech na <see cref="UnitRole"/>.</summary>
        private static readonly KeyValuePair<string, UnitRole>[] RoleNames =
        {
            new KeyValuePair<string, UnitRole>("builder", UnitRole.Builder),
            new KeyValuePair<string, UnitRole>("melee", UnitRole.Melee),
            new KeyValuePair<string, UnitRole>("ranged", UnitRole.Ranged),
        };

        /// <summary>Převod textu v datech na <see cref="AttackStyle"/> (úkol 5.1).</summary>
        private static readonly KeyValuePair<string, AttackStyle>[] AttackStyleNames =
        {
            new KeyValuePair<string, AttackStyle>("melee", AttackStyle.Melee),
            new KeyValuePair<string, AttackStyle>("ranged", AttackStyle.Ranged),
        };

        /// <summary>Soubor, ze kterého definice pochází (relativně k <c>data/</c>) – pro chybové hlášky.</summary>
        public string SourceFile { get; init; } = string.Empty;

        // --- Identita ---

        /// <summary>Id ve tvaru <c>rasa_jednotka</c>, např. <c>elves_archer</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Id rasy (odpovídá složce v <c>data/races/</c>).</summary>
        public string Race { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Role: stavitel, boj zblízka, boj na dálku.</summary>
        public UnitRole Role { get; init; }

        // --- Cena ---

        /// <summary>Cena výroby (seřazeno podle id suroviny).</summary>
        public IReadOnlyList<ResourceAmount> Cost { get; init; } = Array.Empty<ResourceAmount>();

        /// <summary>Doba výroby v krocích.</summary>
        public int BuildTime { get; init; }

        /// <summary>Kolik populace jednotka zabírá (limit hráče je 200).</summary>
        public int Population { get; init; }

        // --- Životy ---

        /// <summary>Maximální počet životů.</summary>
        public int MaxHp { get; init; }

        /// <summary>Regenerace životů za krok (může být 0).</summary>
        public Fix HpRegen { get; init; }

        // --- Mana (úkol 5.2) ---

        /// <summary>Maximální mana (<c>max_mana</c>); jednotky bez magie mají 0. Jednotka vzniká s plnou manou.</summary>
        public int MaxMana { get; init; }

        /// <summary>Doplňování many za krok (<c>mana_regen</c>, může být 0), nejvýš na <see cref="MaxMana"/>.</summary>
        public Fix ManaRegen { get; init; }

        // --- Obrana ---

        /// <summary>Hodnota brnění (snižuje poškození).</summary>
        public int Armor { get; init; }

        /// <summary>Typ brnění (odkaz do <c>combat.json</c>).</summary>
        public string ArmorType { get; init; } = string.Empty;

        // --- Útok ---

        /// <summary>Styl útoku (<c>attack_style</c>, úkol 5.1): zblízka, nebo na dálku.</summary>
        public AttackStyle AttackStyle { get; init; }

        /// <summary>
        /// Výjimka z pravidla „Cíle útoku“ (<c>can_target_air</c>, nepovinné):
        /// null = platí pravidlo odvozené ze stylu útoku a způsobu pohybu
        /// (<see cref="Systems.Combat.TargetRules"/>), jinak přepíše, zda smí útočit na letce.
        /// </summary>
        public bool? CanTargetAirOverride { get; init; }

        /// <summary>Výjimka z pravidla „Cíle útoku“ pro pozemní cíle (<c>can_target_ground</c>, nepovinné); null = pravidlo.</summary>
        public bool? CanTargetGroundOverride { get; init; }

        /// <summary>Základní poškození jednoho útoku.</summary>
        public int Damage { get; init; }

        /// <summary>Typ útoku (odkaz do <c>combat.json</c>).</summary>
        public string DamageType { get; init; } = string.Empty;

        /// <summary>Dosah útoku v dlaždicích.</summary>
        public Fix AttackRange { get; init; }

        /// <summary>Prodleva mezi útoky v krocích.</summary>
        public int AttackCooldown { get; init; }

        // --- Pohyb ---

        /// <summary>
        /// Způsob pohybu (odkaz do <c>movement.json</c>): <c>ground</c>, <c>naval</c>,
        /// <c>hybrid</c> nebo <c>air</c>. Určuje, po kterém terénu jednotka smí jít a jak rychle.
        /// </summary>
        public string MovementType { get; init; } = string.Empty;

        /// <summary>Rychlost pohybu v dlaždicích za krok.</summary>
        public Fix MoveSpeed { get; init; }

        /// <summary>Poloměr kolize v dlaždicích.</summary>
        public Fix CollisionRadius { get; init; }

        // --- Vidění ---

        /// <summary>Dohled v dlaždicích (mlha války).</summary>
        public Fix SightRange { get; init; }

        // --- Schopnosti ---

        /// <summary>Id schopností (odkazy do <c>data/abilities/</c>).</summary>
        public IReadOnlyList<string> Abilities { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Definice schopností ve stejném pořadí jako <see cref="Abilities"/> (úkol 5.2).
        /// Propojí je <see cref="GameData"/> po úspěšné validaci, aby simulace nemusela
        /// za běhu hledat schopnosti podle textového id. Index v tomto seznamu je i index
        /// cooldownu schopnosti v <see cref="GameWorld.Combatant.AbilityCooldowns"/>.
        /// </summary>
        public IReadOnlyList<AbilityDef> AbilityDefs { get; internal set; } = Array.Empty<AbilityDef>();

        /// <summary>Index schopnosti <paramref name="abilityId"/> v <see cref="AbilityDefs"/>, nebo −1.</summary>
        public int IndexOfAbility(string abilityId)
        {
            for (int i = 0; i < AbilityDefs.Count; i++)
            {
                if (string.Equals(AbilityDefs[i].Id, abilityId, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        // --- Stavitel (jen role builder; jinak 0 / prázdné) ---

        /// <summary>Rychlost těžby: suroviny za krok.</summary>
        public Fix GatherRate { get; init; }

        /// <summary>Kolik surovin unese najednou.</summary>
        public int CarryCapacity { get; init; }

        /// <summary>Budovy, které umí postavit (id budov vlastní rasy).</summary>
        public IReadOnlyList<string> CanBuild { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Suroviny, které stavitel umí těžit (<c>can_gather</c>, nepovinné, úkol 4.4).
        /// Prázdný seznam = všechny suroviny (dnešní stavitelé obou ras). Pole je
        /// připravené pro pozdější jednotky, které těží jen něco (rybářská loď,
        /// hybridní stavitel – TASKS.md E.4).
        /// </summary>
        public IReadOnlyList<string> CanGather { get; init; } = Array.Empty<string>();

        /// <summary>
        /// True, pokud jednotka umí těžit surovinu <paramref name="resourceId"/>:
        /// je to stavitel a surovina je v <see cref="CanGather"/> (nebo je seznam prázdný).
        /// </summary>
        public bool CanGatherResource(string resourceId)
        {
            if (Role != UnitRole.Builder)
            {
                return false;
            }

            if (CanGather.Count == 0)
            {
                return true;
            }

            foreach (string id in CanGather)
            {
                if (string.Equals(id, resourceId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // --- Vizuál ---

        /// <summary>Vzhled (jen pro prezentaci).</summary>
        public VisualDef Visual { get; init; } = new VisualDef();

        /// <summary>
        /// Přečte jednotku ze souboru. Kontroluje typy a rozsahy hodnot,
        /// shodu id s názvem souboru a rasy se složkou. Odkazy na jiné soubory
        /// (suroviny, typy brnění, budovy) ověří až <see cref="GameDataValidator"/>.
        /// </summary>
        internal static UnitDef Parse(JsonObjectReader reader, string sourceFile, string expectedId, string expectedRace)
        {
            string id = reader.ReadId("id");
            string race = reader.ReadId("race");
            reader.ValidateIdentity(id, race, expectedId, expectedRace);
            UnitRole role = reader.ReadEnum("role", RoleNames);

            var unit = new UnitDef
            {
                SourceFile = sourceFile,
                Id = id,
                Race = race,
                Name = reader.ReadString("name"),
                Role = role,
                Cost = ResourceAmount.ReadCost(reader, "cost"),
                BuildTime = reader.ReadInt("build_time", 1, DataLimits.MaxDurationTicks),
                Population = reader.ReadInt("population", 1, DataLimits.MaxPopulation),
                MaxHp = reader.ReadInt("max_hp", 1, DataLimits.MaxHitPoints),
                HpRegen = reader.ReadFix("hp_regen", Fix.Zero, DataLimits.MaxRegenPerTick),
                MaxMana = reader.ReadInt("max_mana", 0, DataLimits.MaxMana),
                ManaRegen = reader.ReadFix("mana_regen", Fix.Zero, DataLimits.MaxRegenPerTick),
                Armor = reader.ReadInt("armor", 0, DataLimits.MaxCombatValue),
                ArmorType = reader.ReadId("armor_type"),
                AttackStyle = reader.ReadEnum("attack_style", AttackStyleNames),
                CanTargetAirOverride = reader.Has("can_target_air") ? reader.ReadBool("can_target_air") : null,
                CanTargetGroundOverride = reader.Has("can_target_ground") ? reader.ReadBool("can_target_ground") : null,
                Damage = reader.ReadInt("damage", 0, DataLimits.MaxCombatValue),
                DamageType = reader.ReadId("damage_type"),
                AttackRange = reader.ReadFix("attack_range", Fix.Epsilon, DataLimits.MaxDistance),
                AttackCooldown = reader.ReadInt("attack_cooldown", 1, DataLimits.MaxDurationTicks),
                MovementType = reader.ReadId("movement_type"),
                MoveSpeed = reader.ReadFix("move_speed", Fix.Epsilon, DataLimits.MaxSpeed),
                CollisionRadius = reader.ReadFix("collision_radius", Fix.Epsilon, DataLimits.MaxCollisionRadius),
                SightRange = reader.ReadFix("sight_range", Fix.Epsilon, DataLimits.MaxDistance),
                Abilities = reader.ReadIdList("abilities"),
                GatherRate = role == UnitRole.Builder ? reader.ReadFix("gather_rate", Fix.Epsilon, DataLimits.MaxGatherRate) : Fix.Zero,
                CarryCapacity = role == UnitRole.Builder ? reader.ReadInt("carry_capacity", 1, DataLimits.MaxResourceAmount) : 0,
                CanBuild = role == UnitRole.Builder ? reader.ReadIdList("can_build") : Array.Empty<string>(),
                CanGather = role == UnitRole.Builder && reader.Has("can_gather") ? reader.ReadIdList("can_gather") : Array.Empty<string>(),
                Visual = ReadVisual(reader),
            };

            if (role != UnitRole.Builder)
            {
                foreach (string key in BuilderOnlyKeys)
                {
                    if (reader.Has(key))
                    {
                        reader.AddError(key, "pole je povolené jen pro roli \"builder\".");
                    }
                }
            }

            reader.EnsureNoUnknownKeys();
            return unit;
        }

        private static VisualDef ReadVisual(JsonObjectReader reader)
        {
            JsonObjectReader? visual = reader.ReadObject("visual");
            return visual == null ? new VisualDef() : VisualDef.Parse(visual);
        }
    }
}
