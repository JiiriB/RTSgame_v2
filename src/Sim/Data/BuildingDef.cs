using System;
using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Definice typu budovy z <c>data/races/&lt;rasa&gt;/buildings/&lt;id&gt;.json</c>.
    /// </summary>
    /// <remarks>
    /// Podle CLAUDE.md (sekce 4): cena, čas stavby, životy, brnění, velikost
    /// v dlaždicích, co vyrábí, zda slouží jako sklad surovin a případně
    /// přidaná populace. Navíc dohled (mlha války).
    /// </remarks>
    public sealed class BuildingDef
    {
        /// <summary>Soubor, ze kterého definice pochází (relativně k <c>data/</c>).</summary>
        public string SourceFile { get; init; } = string.Empty;

        /// <summary>Id ve tvaru <c>rasa_budova</c>, např. <c>undead_barracks</c>.</summary>
        public string Id { get; init; } = string.Empty;

        /// <summary>Id rasy.</summary>
        public string Race { get; init; } = string.Empty;

        /// <summary>Zobrazovaný název.</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>Cena stavby (seřazeno podle id suroviny).</summary>
        public IReadOnlyList<ResourceAmount> Cost { get; init; } = Array.Empty<ResourceAmount>();

        /// <summary>Doba stavby v krocích.</summary>
        public int BuildTime { get; init; }

        /// <summary>Maximální počet životů.</summary>
        public int MaxHp { get; init; }

        /// <summary>Hodnota brnění.</summary>
        public int Armor { get; init; }

        /// <summary>Typ brnění (odkaz do <c>combat.json</c>).</summary>
        public string ArmorType { get; init; } = string.Empty;

        /// <summary>Šířka v dlaždicích (osa X).</summary>
        public int Width { get; init; }

        /// <summary>Hloubka v dlaždicích (osa Y mapy).</summary>
        public int Height { get; init; }

        /// <summary>Jednotky, které budova vyrábí (id jednotek vlastní rasy), v pořadí tlačítek.</summary>
        public IReadOnlyList<string> Produces { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Suroviny, které budova jako sklad přijímá (<c>accepts</c>, úkol 4.2).
        /// Prázdný seznam = budova není sklad. Stavitel nese, co určuje ložisko
        /// (<c>yields</c>), a odnese to do nejbližšího skladu, který to přijímá –
        /// pozdější specializované sklady (zpracování oceli, E.2) jsou jen změna dat.
        /// </summary>
        public IReadOnlyList<string> Accepts { get; init; } = Array.Empty<string>();

        /// <summary>True, pokud budova přijímá aspoň jednu surovinu (je to sklad).</summary>
        public bool IsResourceDropOff => Accepts.Count > 0;

        /// <summary>
        /// Terény (id z <c>movement.json</c>), na kterých smí stát KAŽDÁ dlaždice
        /// budovy (<c>allowed_terrain</c>, úkol 4.3). Neprázdný seznam. Budovy na
        /// vodě a na pobřeží (přístav) jsou otevřená otázka – pak jen jiná data.
        /// </summary>
        public IReadOnlyList<string> AllowedTerrain { get; init; } = Array.Empty<string>();

        /// <summary>True, pokud smí dlaždice budovy ležet na terénu <paramref name="terrainId"/>.</summary>
        public bool AllowsTerrain(string terrainId)
        {
            foreach (string allowed in AllowedTerrain)
            {
                if (allowed == terrainId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True, pokud budova jako sklad přijímá surovinu <paramref name="resourceId"/>.</summary>
        public bool AcceptsResource(string resourceId)
        {
            foreach (string accepted in Accepts)
            {
                if (accepted == resourceId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Populace, kterou budova přidává. Nepovinné pole, výchozí 0.
        /// Jak se to sčítá s limitem 200, se teprve rozhodne.
        /// </summary>
        public int PopulationProvided { get; init; }

        /// <summary>Dohled v dlaždicích.</summary>
        public Fix SightRange { get; init; }

        /// <summary>Vzhled (jen pro prezentaci).</summary>
        public VisualDef Visual { get; init; } = new VisualDef();

        /// <summary>Přečte budovu ze souboru (typy, rozsahy, shoda id a rasy se souborem).</summary>
        internal static BuildingDef Parse(JsonObjectReader reader, string sourceFile, string expectedId, string expectedRace)
        {
            string id = reader.ReadId("id");
            string race = reader.ReadId("race");
            reader.ValidateIdentity(id, race, expectedId, expectedRace);

            JsonObjectReader? size = reader.ReadObject("size");
            JsonObjectReader? visual = reader.ReadObject("visual");

            var building = new BuildingDef
            {
                SourceFile = sourceFile,
                Id = id,
                Race = race,
                Name = reader.ReadString("name"),
                Cost = ResourceAmount.ReadCost(reader, "cost"),
                BuildTime = reader.ReadInt("build_time", 1, DataLimits.MaxDurationTicks),
                MaxHp = reader.ReadInt("max_hp", 1, DataLimits.MaxHitPoints),
                Armor = reader.ReadInt("armor", 0, DataLimits.MaxCombatValue),
                ArmorType = reader.ReadId("armor_type"),
                Width = size?.ReadInt("width", 1, DataLimits.MaxBuildingSizeTiles) ?? 1,
                Height = size?.ReadInt("height", 1, DataLimits.MaxBuildingSizeTiles) ?? 1,
                Produces = reader.ReadIdList("produces"),
                Accepts = reader.ReadIdList("accepts"),
                AllowedTerrain = reader.ReadIdList("allowed_terrain"),
                PopulationProvided = reader.ReadOptionalInt("population_provided", 0, 0, DataLimits.MaxPopulationProvided),
                SightRange = reader.ReadFix("sight_range", Fix.Epsilon, DataLimits.MaxDistance),
                Visual = visual == null ? new VisualDef() : VisualDef.Parse(visual),
            };

            if (building.AllowedTerrain.Count == 0 && reader.Has("allowed_terrain"))
            {
                reader.AddError("allowed_terrain", "seznam povoleného terénu nesmí být prázdný.");
            }

            size?.EnsureNoUnknownKeys();
            reader.EnsureNoUnknownKeys();
            return building;
        }
    }
}
