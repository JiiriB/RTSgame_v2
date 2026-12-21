using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy ekonomických dat (úkol 4.1): typy ložisek v <c>deposits.json</c>,
    /// sada surovin rasy v <c>race.json</c> a volby zápasu v <c>match.json</c>.
    /// </summary>
    /// <remarks>
    /// Testuje se jen to, co je v CLAUDE.md PEVNÉ pravidlo (velikost ↔ počet
    /// stavitelů ↔ chování po vyčerpání, povolený terén, 6 surovin rasy, ocel
    /// a dračí sklo na startu 0). Vyvažovací čísla („ladí se“) se netestují –
    /// jejich změna nemá shodit testy.
    /// </remarks>
    public class EconomyDataTests
    {
        private const string Deposits = GameDataLoader.DepositsFile;
        private const string Match = GameDataLoader.MatchFile;
        private const string ElfRace = "races/elves/race.json";
        private const string ElfArcher = "races/elves/units/elves_archer.json";
        private const string ElfBarracks = "races/elves/buildings/elves_barracks.json";

        /// <summary>Povinná pole typu ložiska (zadání 4.1).</summary>
        public static readonly TheoryData<string> RequiredDepositFields = new TheoryData<string>
        {
            "resource", "yields", "size", "amount", "on_depleted", "allowed_terrain", "max_workers", "gather_multiplier",
        };

        private static GameData Data => TestMaps.Data;

        /// <summary>
        /// Tabulka ložisek z CLAUDE.md: (typ, surovina, strana čtverce, povolené
        /// terény). Hlídá, že data odpovídají rozhodnutí z dokumentu „Ekonomika
        /// a ložiska“ – např. že perly nikdo omylem nepovolí na souši.
        /// </summary>
        public static readonly TheoryData<string, string, int, string[]> DepositTable = new TheoryData<string, string, int, string[]>
        {
            { "gold_mine_large", "wealth", 3, new[] { "land" } },
            { "gold_mine_small", "wealth", 1, new[] { "land" } },
            { "pearls", "wealth", 1, new[] { "shallow_water" } },
            { "tree", "wood", 1, new[] { "land" } },
            { "stone_quarry_large", "stone", 3, new[] { "land" } },
            { "stone_quarry_small", "stone", 1, new[] { "land" } },
            { "iron_mine_large", "steel", 3, new[] { "land" } },
            { "iron_mine_small", "steel", 1, new[] { "land" } },
            { "dragonglass_crystal", "dragonglass", 1, new[] { "land" } },
            { "berry_bush", "food", 1, new[] { "land" } },
            { "fish", "food", 1, new[] { "shallow_water", "deep_water" } },
        };

        /// <summary>
        /// Každý typ z tabulky CLAUDE.md existuje se správnou surovinou, velikostí
        /// a povoleným terénem; stavitel nese tutéž surovinu (v prototypu
        /// <c>yields</c> = <c>resource</c>, zpracování přijde v úkolu E.2).
        /// </summary>
        [Theory]
        [MemberData(nameof(DepositTable))]
        public void DepositType_MatchesSpecificationTable(string id, string resource, int side, string[] terrain)
        {
            DepositTypeDef type = Data.GetDepositType(id);
            Assert.Equal(resource, type.ResourceId);
            Assert.Equal(resource, type.Yields);
            Assert.Equal(side, type.Width);
            Assert.Equal(side, type.Height);
            Assert.Equal(terrain.OrderBy(t => t, StringComparer.Ordinal), type.AllowedTerrain.OrderBy(t => t, StringComparer.Ordinal));
        }

        /// <summary>Data neobsahují žádný typ navíc mimo tabulku CLAUDE.md.</summary>
        [Fact]
        public void DepositTypes_AreExactlyTheSpecificationTable()
        {
            var expected = DepositTable.Select(row => row.Data.Item1).OrderBy(id => id, StringComparer.Ordinal);
            Assert.Equal(expected, Data.DepositTypes.Select(t => t.Id));
        }

        /// <summary>
        /// Pevné pravidlo CLAUDE.md: velikost určuje počet stavitelů
        /// (1×1 → 1, 2×2 → 3, 3×3 → 5) i chování po vyčerpání (1×1 zmizí,
        /// 3×3 zůstane). Platí pro KAŽDÝ typ v datech, i budoucí.
        /// </summary>
        [Fact]
        public void MaxWorkersAndDepletion_FollowSize()
        {
            var workersBySide = new Dictionary<int, int> { [1] = 1, [2] = 3, [3] = 5 };
            foreach (DepositTypeDef type in Data.DepositTypes)
            {
                Assert.Equal(type.Width, type.Height);
                Assert.True(workersBySide.ContainsKey(type.Width), type.Id + ": nečekaná velikost " + type.Width + ".");
                Assert.Equal(workersBySide[type.Width], type.MaxWorkers);

                if (type.Width == 1)
                {
                    Assert.Equal(DepositDepletion.Remove, type.OnDepleted);
                    Assert.False(type.IsPermanent);
                }
                else if (type.Width == 3)
                {
                    Assert.Equal(DepositDepletion.Remain, type.OnDepleted);
                    Assert.True(type.IsPermanent);
                }
            }
        }

        /// <summary>
        /// Násobič těžby je kladný a nejvýš 1 (žádné ložisko netěží rychleji
        /// než základní rychlost stavitele) – a je to Fix, ne float.
        /// </summary>
        [Fact]
        public void GatherMultiplier_IsPositiveAtMostOne()
        {
            foreach (DepositTypeDef type in Data.DepositTypes)
            {
                Assert.True(type.GatherMultiplier > Fix.Zero && type.GatherMultiplier <= Fix.One, type.Id);
            }
        }

        /// <summary>
        /// Chybějící povinné pole typu ložiska = chyba validace (hra se nespustí).
        /// Bez toho by chybějící <c>allowed_terrain</c> tiše povolil ložisko kdekoli.
        /// </summary>
        [Theory]
        [MemberData(nameof(RequiredDepositFields))]
        public void MissingDepositField_IsReported(string field)
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => FirstDepositType(root).Remove(field));
            data.AssertError(Deposits, field, "chybí");
        }

        /// <summary>Neznámý terén v <c>allowed_terrain</c> (odkaz do movement.json) se ohlásí.</summary>
        [Fact]
        public void UnknownAllowedTerrain_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => FirstDepositType(root)["allowed_terrain"] = new JsonArray("lava"));
            data.AssertError(Deposits, "allowed_terrain", "lava");
        }

        /// <summary>Prázdný seznam povoleného terénu = ložisko, které nejde nikam položit.</summary>
        [Fact]
        public void EmptyAllowedTerrain_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => FirstDepositType(root)["allowed_terrain"] = new JsonArray());
            data.AssertError(Deposits, "allowed_terrain", "nesmí být prázdný");
        }

        /// <summary>Neznámá surovina v <c>yields</c> (odkaz do resources.json) se ohlásí.</summary>
        [Fact]
        public void UnknownYields_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => FirstDepositType(root)["yields"] = "gold");
            data.AssertError(Deposits, "yields", "gold");
        }

        /// <summary>
        /// <c>max_workers</c> mimo rozsah: 0 stavitelů nedává smysl, víc stavitelů,
        /// než má ložisko sousedních dlaždic (1×1 → 8), se k němu nevejde.
        /// </summary>
        [Theory]
        [InlineData(0)]
        [InlineData(9)]
        public void MaxWorkersOutOfRange_IsReported(int workers)
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => FirstDepositType(root)["max_workers"] = workers);
            data.AssertError(Deposits, "max_workers", "rozsah");
        }

        /// <summary>Násobič těžby jako desetinné číslo (0.8) se odmítne – zapisuje se zlomkem "4/5".</summary>
        [Fact]
        public void DecimalGatherMultiplier_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => FirstDepositType(root)["gather_multiplier"] = 0.8);
            data.AssertError(Deposits, "gather_multiplier", "zlomek");
        }

        /// <summary>Chybějící pravidlo férovosti startů je chyba (validace mapy ho potřebuje).</summary>
        [Fact]
        public void MissingStartFairness_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(Deposits, root => root.Remove("start_fairness"));
            data.AssertError(Deposits, "start_fairness", "chybí");
        }

        /// <summary>
        /// Každá rasa má přesně 6 surovin (HUD má 6 slotů) a pro každou
        /// startovní částku; ocel a dračí sklo se na startu nedávají.
        /// </summary>
        [Fact]
        public void EachRace_HasSixResourcesWithStartingAmounts()
        {
            foreach (RaceDef race in Data.Races)
            {
                Assert.Equal(RaceDef.ResourceSlotCount, race.Resources.Count);
                Assert.Equal(race.Resources.Count, race.Resources.Distinct(StringComparer.Ordinal).Count());
                Assert.Equal(race.Resources, race.StartingResources.Select(item => item.ResourceId));
                Assert.Equal(0, race.GetStartingAmount("steel"));
                Assert.Equal(0, race.GetStartingAmount("dragonglass"));
            }
        }

        /// <summary>Rasa s 5 surovinami se odmítne – kód počítá se 6 sloty.</summary>
        [Fact]
        public void RaceWithFiveResources_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfRace, race =>
            {
                race["resources"] = new JsonArray("wealth", "wood", "stone", "steel", "food");
                race["starting_resources"]!.AsObject().Remove("dragonglass");
            });
            data.AssertError(ElfRace, "resources", "přesně 6");
        }

        /// <summary>Startovní suroviny musí mít položku pro každou surovinu sady (i nulu).</summary>
        [Fact]
        public void MissingStartingAmount_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfRace, race => race["starting_resources"]!.AsObject().Remove("steel"));
            data.AssertError(ElfRace, "starting_resources", "steel");
        }

        /// <summary>Neznámá surovina v sadě rasy (odkaz do resources.json) se ohlásí.</summary>
        [Fact]
        public void UnknownRaceResource_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfRace, race =>
            {
                race["resources"] = new JsonArray("wealth", "wood", "stone", "steel", "dragonglass", "mana");
                JsonObject starting = race["starting_resources"]!.AsObject();
                starting.Remove("food");
                starting["mana"] = 0;
            });
            data.AssertError(ElfRace, "resources", "mana");
        }

        /// <summary>
        /// Jednotka nesmí stát surovinu, kterou její rasa nemá – hráč by ji
        /// nikdy nezaplatil (rasa může později nahradit např. jídlo jinou surovinou).
        /// </summary>
        [Fact]
        public void UnitCostOutsideRaceResources_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfRace, race =>
            {
                race["resources"] = new JsonArray("wealth", "wood", "stone", "steel", "dragonglass", "wealth_bis");
                JsonObject starting = race["starting_resources"]!.AsObject();
                starting.Remove("food");
                starting["wealth_bis"] = 0;
            });
            data.Edit("resources.json", root => root["resources"]!.AsArray().Add(new JsonObject { ["id"] = "wealth_bis", ["name"] = "Test" }));
            data.Edit(ElfArcher, unit => unit["cost"] = new JsonObject { ["food"] = 1 });
            data.AssertError(ElfArcher, "cost", "food", "není v sadě surovin rasy");
        }

        /// <summary>
        /// Sklady (úkol 4.2): hlavní budova obou ras přijímá všech 6 surovin
        /// rasy (v prototypu jediný sklad), kasárna nejsou sklad.
        /// </summary>
        [Theory]
        [InlineData("elves")]
        [InlineData("undead")]
        public void MainBuilding_AcceptsAllRaceResources_BarracksNone(string raceId)
        {
            RaceDef race = Data.GetRace(raceId);
            BuildingDef main = Data.GetBuilding(race.MainBuilding);
            Assert.Equal(race.Resources.OrderBy(id => id, StringComparer.Ordinal), main.Accepts.OrderBy(id => id, StringComparer.Ordinal));
            Assert.True(main.IsResourceDropOff);
            Assert.All(race.Resources, id => Assert.True(main.AcceptsResource(id)));

            BuildingDef barracks = Data.GetBuilding(raceId + "_barracks");
            Assert.Empty(barracks.Accepts);
            Assert.False(barracks.IsResourceDropOff);
        }

        /// <summary>Sklad nesmí přijímat surovinu mimo sadu rasy – hráč by ji nemohl mít v zásobě.</summary>
        [Fact]
        public void AcceptsOutsideRaceResources_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfBarracks, building => building["accepts"] = new JsonArray("mana"));
            data.AssertError(ElfBarracks, "accepts", "mana", "není v sadě surovin rasy");
        }

        /// <summary>
        /// Povolený terén budov (úkol 4.3): všechny budovy prototypu stojí jen
        /// na souši; neznámý terén, prázdný seznam i chybějící pole jsou chyby.
        /// </summary>
        [Fact]
        public void Buildings_StandOnLandOnly()
        {
            Assert.All(Data.Buildings, building => Assert.Equal(new[] { "land" }, building.AllowedTerrain));
        }

        /// <summary>Neznámý terén v <c>allowed_terrain</c> budovy je chyba (odkaz do movement.json).</summary>
        [Fact]
        public void BuildingUnknownTerrain_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfBarracks, building => building["allowed_terrain"] = new JsonArray("lava"));
            data.AssertError(ElfBarracks, "allowed_terrain", "lava");
        }

        /// <summary>Prázdný nebo chybějící <c>allowed_terrain</c> budovy je chyba.</summary>
        [Fact]
        public void BuildingEmptyOrMissingTerrain_IsReported()
        {
            using (var data = new DataFixture())
            {
                data.Edit(ElfBarracks, building => building["allowed_terrain"] = new JsonArray());
                data.AssertError(ElfBarracks, "allowed_terrain", "nesmí být prázdný");
            }

            using (var data = new DataFixture())
            {
                data.Edit(ElfBarracks, building => building.Remove("allowed_terrain"));
                data.AssertError(ElfBarracks, "allowed_terrain");
            }
        }

        /// <summary>Chybějící pole <c>accepts</c> u budovy je chyba (sklad musí být řečen výslovně).</summary>
        [Fact]
        public void MissingAccepts_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfBarracks, building => building.Remove("accepts"));
            data.AssertError(ElfBarracks, "accepts");
        }

        /// <summary>
        /// Volby zápasu: nízká / normální / vysoká = 50 / 100 / 200 %
        /// pro bohatost i startovní suroviny (CLAUDE.md, „Nastavení zápasu“).
        /// </summary>
        [Fact]
        public void MatchOptions_HaveLowNormalHigh()
        {
            MatchOptions match = Data.Match;
            Assert.Equal(new[] { 50, 100, 200 }, new[] { "low", "normal", "high" }.Select(id => match.FindResourceRichness(id)!.Percent));
            Assert.Equal(new[] { 50, 100, 200 }, new[] { "low", "normal", "high" }.Select(id => match.FindStartingResources(id)!.Percent));
            Assert.Equal("normal", match.DefaultResourceRichness);
            Assert.Equal("normal", match.DefaultStartingResources);
        }

        /// <summary>Výchozí volba, která není v seznamu, se ohlásí.</summary>
        [Fact]
        public void UnknownDefaultOption_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(Match, root => root["default_resource_richness"] = "infinite");
            data.AssertError(Match, "default_resource_richness", "infinite");
        }

        /// <summary>Chybějící <c>match.json</c> je chyba – nastavení zápasu by nemělo z čeho vybírat.</summary>
        [Fact]
        public void MissingMatchFile_IsReported()
        {
            using var data = new DataFixture();
            data.Delete(Match);
            data.AssertError(Match, "soubor chybí");
        }

        /// <summary>
        /// Každá surovina má ikonu pro HUD (úkol 6.3) a soubor ikony v projektu
        /// existuje – překlep v cestě by se jinak projevil až prázdným slotem ve hře.
        /// </summary>
        [Fact]
        public void EveryResource_HasExistingIcon()
        {
            const string godotPrefix = "res://";
            foreach (ResourceDef resource in Data.Resources)
            {
                Assert.NotNull(resource.Icon);
                Assert.StartsWith(godotPrefix, resource.Icon, StringComparison.Ordinal);
                string file = Path.Combine(RepoPaths.RepositoryRoot, resource.Icon!.Substring(godotPrefix.Length));
                Assert.True(File.Exists(file), $"Ikona suroviny '{resource.Id}' neexistuje: {resource.Icon}");
            }
        }

        /// <summary>
        /// Cesta k ikoně mimo projekt Godot (bez <c>res://</c>) se při načtení
        /// odmítne – po exportu hry by soubor na disku hráče neexistoval.
        /// </summary>
        [Fact]
        public void ResourceIconOutsideGodotProject_IsReported()
        {
            using var data = new DataFixture();
            data.Edit("resources.json", root => root["resources"]![0]!["icon"] = "C:/ikony/wealth.png");
            data.AssertError("resources.json", "icon", "res://");
        }

        private static JsonObject FirstDepositType(JsonObject root) => root["deposit_types"]![0]!.AsObject();
    }
}
