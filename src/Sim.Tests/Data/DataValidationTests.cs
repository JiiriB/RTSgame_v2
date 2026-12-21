using System.IO;
using System.Text.Json.Nodes;
using Rts.Sim.Data;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy validace dat: každý test vezme platná data, rozbije v nich
    /// JEDNU věc a ověří, že načítání selže se srozumitelnou chybou
    /// (soubor + pole + popis).
    /// </summary>
    /// <remarks>
    /// Proč je to důležité: data budou upravovat lidé (vyvažování čísel)
    /// a generovat skripty. Chyba v datech, která projde, se projeví až
    /// ve hře – jako podivné chování, nebo hůř, jako desync.
    /// </remarks>
    public class DataValidationTests
    {
        private const string ElfArcher = "races/elves/units/elves_archer.json";
        private const string ElfWarrior = "races/elves/units/elves_warrior.json";
        private const string ElfBuilder = "races/elves/units/elves_builder.json";
        private const string ElfBarracks = "races/elves/buildings/elves_barracks.json";
        private const string ElfMain = "races/elves/buildings/elves_main_building.json";

        /// <summary>Neexistující složka s daty je jasná chyba, ne prázdná hra.</summary>
        [Fact]
        public void MissingDataDirectory_Throws()
        {
            Assert.Throws<DirectoryNotFoundException>(() => GameDataLoader.Load(Path.Combine(Path.GetTempPath(), "neexistuje-rts-data")));
        }

        /// <summary>
        /// Desetinné číslo (1.5) se odmítne a hláška poradí zápis zlomkem.
        /// Hlavní pojistka proti tomu, aby se do simulace dostal float.
        /// </summary>
        [Fact]
        public void DecimalNumber_IsRejectedWithHint()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["move_speed"] = 1.5);
            data.AssertError(ElfArcher, "move_speed", "zlomek");
        }

        /// <summary>
        /// Dohled musí být větší než kolizní poloměr (CLAUDE.md, „Mlha války“):
        /// jinak by jednotka mohla narazit do překážky, kterou její tým ještě
        /// nevidí, a hledání cesty by o ní nevědělo.
        /// </summary>
        [Fact]
        public void SightRangeNotAboveCollisionRadius_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["sight_range"] = "1/4");
            data.AssertError(ElfArcher, "sight_range", "collision_radius");
        }

        /// <summary>Desetinné číslo je chyba i v celočíselném poli.</summary>
        [Fact]
        public void DecimalNumberInIntegerField_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["max_hp"] = 420.5);
            data.AssertError(ElfArcher, "max_hp", "desetinná");
        }

        /// <summary>Neplatný zlomek v textu se ohlásí.</summary>
        [Fact]
        public void InvalidFraction_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["move_speed"] = "3/0");
            data.AssertError(ElfArcher, "move_speed", "neplatný zlomek");
        }

        /// <summary>Překlep v názvu pole se ohlásí (jinak by pole tiše chybělo).</summary>
        [Fact]
        public void UnknownKey_IsReportedAsTypo()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["max_hpp"] = 100);
            data.AssertError(ElfArcher, "max_hpp", "neznámé pole");
        }

        /// <summary>Chybějící povinné pole se ohlásí.</summary>
        [Fact]
        public void MissingRequiredField_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit.Remove("sight_range"));
            data.AssertError(ElfArcher, "sight_range", "chybí");
        }

        /// <summary>Hodnoty mimo rozsah: 0 životů, populace nad limit 200.</summary>
        [Fact]
        public void ValuesOutOfRange_AreReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit =>
            {
                unit["max_hp"] = 0;
                unit["population"] = 201;
                unit["armor"] = -1;
            });

            GameDataException exception = data.AssertError(ElfArcher, "max_hp", "rozsah");
            Assert.Contains(exception.Errors, e => e.Contains("population") && e.Contains("rozsah"));
            Assert.Contains(exception.Errors, e => e.Contains("armor") && e.Contains("rozsah"));
        }

        /// <summary>Špatný typ hodnoty (text místo čísla) se ohlásí.</summary>
        [Fact]
        public void WrongValueType_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["build_time"] = "dlouho");
            data.AssertError(ElfArcher, "build_time", "celé číslo");
        }

        /// <summary>Neznámá surovina v ceně (odkaz do resources.json).</summary>
        [Fact]
        public void UnknownResourceInCost_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["cost"] = new JsonObject { ["gold"] = 10 });
            data.AssertError(ElfArcher, "cost", "gold");
        }

        /// <summary>Neznámý typ brnění a útoku (odkazy do combat.json).</summary>
        [Fact]
        public void UnknownCombatTypes_AreReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit =>
            {
                unit["armor_type"] = "plate";
                unit["damage_type"] = "fire";
            });

            GameDataException exception = data.AssertError(ElfArcher, "armor_type", "plate");
            Assert.Contains(exception.Errors, e => e.Contains("damage_type") && e.Contains("fire"));
        }

        /// <summary>Neznámá role jednotky – hláška vypíše povolené hodnoty.</summary>
        [Fact]
        public void UnknownRole_ListsAllowedValues()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["role"] = "mage");
            data.AssertError(ElfArcher, "role", "builder, melee, ranged");
        }

        /// <summary>Kasárna nesmí vyrábět jednotku cizí rasy.</summary>
        [Fact]
        public void BuildingProducingOtherRaceUnit_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfBarracks, b => b["produces"] = new JsonArray("elves_warrior", "undead_warrior"));
            data.AssertError(ElfBarracks, "produces", "undead_warrior", "jiné rase");
        }

        /// <summary>Budova nesmí vyrábět neexistující jednotku.</summary>
        [Fact]
        public void BuildingProducingUnknownUnit_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfBarracks, b => b["produces"] = new JsonArray("elves_dragon"));
            data.AssertError(ElfBarracks, "produces", "elves_dragon");
        }

        /// <summary>Pole stavitele (těžba, nosnost) nesmí mít jiná role.</summary>
        [Fact]
        public void BuilderFieldsOnWarrior_AreReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfWarrior, unit => unit["gather_rate"] = "1/5");
            data.AssertError(ElfWarrior, "gather_rate", "jen pro roli");
        }

        /// <summary>Stavitel musí mít pole stavitele.</summary>
        [Fact]
        public void BuilderWithoutGatherRate_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfBuilder, unit => unit.Remove("gather_rate"));
            data.AssertError(ElfBuilder, "gather_rate", "chybí");
        }

        /// <summary>Id musí odpovídat názvu souboru (jinak se data těžko hledají).</summary>
        [Fact]
        public void IdNotMatchingFileName_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["id"] = "elves_bowman");
            data.AssertError(ElfArcher, "id", "názvu souboru");
        }

        /// <summary>Id jednotky musí začínat rasou (konvence rasa_jednotka).</summary>
        [Fact]
        public void IdWithoutRacePrefix_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["id"] = "archer");
            data.Write("races/elves/units/archer.json", File.ReadAllText(Path.Combine(data.RootPath, ElfArcher)));
            data.Delete(ElfArcher);
            data.Edit(ElfBarracks, b => b["produces"] = new JsonArray("elves_warrior", "archer"));
            data.AssertError("races/elves/units/archer.json", "id", "elves_");
        }

        /// <summary>Velká písmena v id jsou zakázaná.</summary>
        [Fact]
        public void UppercaseId_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["armor_type"] = "Light");
            data.AssertError(ElfArcher, "armor_type", "neplatné id");
        }

        /// <summary>
        /// Neúplná tabulka násobitelů se ohlásí – v boji by jinak chyběl
        /// násobitel pro některou kombinaci.
        /// </summary>
        [Fact]
        public void IncompleteCombatTable_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(GameDataLoader.CombatFile, combat => combat["multipliers_percent"]!["pierce"]!.AsObject().Remove("heavy"));
            data.AssertError(GameDataLoader.CombatFile, "pierce", "heavy");
        }

        /// <summary>Chybějící řádek tabulky násobitelů se ohlásí.</summary>
        [Fact]
        public void MissingCombatTableRow_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(GameDataLoader.CombatFile, combat => combat["multipliers_percent"]!.AsObject().Remove("magic"));
            data.AssertError(GameDataLoader.CombatFile, "multipliers_percent", "magic");
        }

        /// <summary>
        /// Syntakticky rozbitý JSON se ohlásí s číslem řádku.
        /// Zároveň ověřuje, že rozbitý combat.json NEVYVOLÁ lavinu
        /// navazujících chyb („neznámý typ brnění“ u každé jednotky) –
        /// kontrola odkazů běží až po bezchybném načtení souborů.
        /// </summary>
        [Fact]
        public void InvalidJsonSyntax_IsReportedWithoutFollowUpErrors()
        {
            using var data = new DataFixture();
            data.Write(GameDataLoader.CombatFile, "{ \"minimum_damage\": 1,\n  \"attack_types\": [ ");
            GameDataException exception = data.AssertError(GameDataLoader.CombatFile, "neplatný JSON", "řádku");
            Assert.Single(exception.Errors);
        }

        /// <summary>Komentáře v JSON nejsou povolené (přísný JSON pro všechny nástroje).</summary>
        [Fact]
        public void CommentsInJson_AreRejected()
        {
            using var data = new DataFixture();
            data.Replace(ElfArcher, "\"max_hp\"", "// životy\n  \"max_hp\"");
            data.AssertError(ElfArcher, "neplatný JSON");
        }

        /// <summary>Duplicitní klíč v jednom objektu je chyba – nebylo by jasné, která hodnota platí.</summary>
        [Fact]
        public void DuplicateKey_IsReported()
        {
            using var data = new DataFixture();
            data.Replace(ElfArcher, "\"max_hp\": 420,", "\"max_hp\": 420, \"max_hp\": 500,");
            data.AssertError(ElfArcher, "max_hp", "dvakrát");
        }

        /// <summary>Hlavní budova musí být sklad surovin (CLAUDE.md: „sklad surovin, výroba stavitelů“).</summary>
        [Fact]
        public void MainBuildingWithoutDropOff_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfMain, b => b["accepts"] = new JsonArray());
            data.AssertError("races/elves/race.json", "main_building", "sklad");
        }

        /// <summary>Chybějící soubor rasy se ohlásí.</summary>
        [Fact]
        public void MissingRaceFile_IsReported()
        {
            using var data = new DataFixture();
            data.Delete("races/undead/race.json");
            data.AssertError("races/undead/race.json", "chybí");
        }

        /// <summary>
        /// Zkratka portrétu (<c>visual.label</c>, úkol 6.4) má 1–3 znaky – delší se do
        /// malé ikony v HUD nevejde, prázdná by portrét nechala bez textu.
        /// </summary>
        [Theory]
        [InlineData("")]
        [InlineData("Stře")]
        public void InvalidVisualLabel_IsReported(string label)
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["visual"]!["label"] = label);
            data.AssertError(ElfArcher, "label", "1 až 3");
        }

        /// <summary>Neplatná barva ve vizuálu se ohlásí už při startu.</summary>
        [Fact]
        public void InvalidVisualColor_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["visual"]!["color"] = "green");
            data.AssertError(ElfArcher, "visual", "color", "#RRGGBB");
        }

        /// <summary>
        /// Chyby ve více souborech se ohlásí VŠECHNY najednou, ne jen první –
        /// opravíš data jedním průchodem.
        /// </summary>
        [Fact]
        public void MultipleErrors_AreAllReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["max_hp"] = 0);
            data.Edit("races/undead/units/undead_archer.json", unit => unit["move_speed"] = 0.25);
            data.Edit(GameDataLoader.ResourcesFile, r => r["extra"] = true);

            GameDataException exception = data.LoadExpectingErrors();
            Assert.True(exception.Errors.Count >= 3, exception.Message);
            Assert.Contains(exception.Errors, e => e.Contains("elves_archer") && e.Contains("max_hp"));
            Assert.Contains(exception.Errors, e => e.Contains("undead_archer") && e.Contains("move_speed"));
            Assert.Contains(exception.Errors, e => e.Contains(GameDataLoader.ResourcesFile) && e.Contains("extra"));
        }

        /// <summary>
        /// Načtení je deterministické: dvě načtení dají stejné pořadí chyb.
        /// Pořadí souborů se seřazuje, nezávisí na souborovém systému.
        /// </summary>
        [Fact]
        public void ErrorOrder_IsStable()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["max_hp"] = 0);
            data.Edit(ElfWarrior, unit => unit["max_hp"] = 0);
            data.Edit("races/undead/units/undead_builder.json", unit => unit["max_hp"] = 0);

            Assert.Equal(data.LoadExpectingErrors().Errors, data.LoadExpectingErrors().Errors);
        }
    }
}
