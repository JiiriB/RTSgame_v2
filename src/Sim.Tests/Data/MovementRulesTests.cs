using System.Text.Json.Nodes;
using Rts.Sim.Data;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy pravidel pohybu (<c>data/movement.json</c>) a pole
    /// <c>movement_type</c> u jednotek.
    /// </summary>
    public class MovementRulesTests
    {
        private const string MovementFile = "movement.json";
        private const string ElfArcher = "races/elves/units/elves_archer.json";

        /// <summary>
        /// Skutečná tabulka odpovídá CLAUDE.md (sekce 4) buňku po buňce.
        /// Proč: tabulka je v datech a snadno se „omylem“ změní při vyvažování;
        /// tento test drží specifikaci a data ve shodě (při záměrné změně
        /// se upraví obojí i test).
        /// </summary>
        [Theory]
        [InlineData("ground", 100, 0, 50, 0)]
        [InlineData("naval", 0, 0, 100, 100)]
        [InlineData("hybrid", 100, 0, 100, 100)]
        [InlineData("air", 100, 100, 100, 100)]
        public void RealTable_MatchesSpecification(string movement, int land, int blocked, int shallow, int deep)
        {
            MovementRules rules = TestMaps.Data.Movement;
            int m = rules.IndexOfMovement(movement);

            Assert.Equal(land, rules.GetSpeedPercent(m, rules.IndexOfTerrain("land")));
            Assert.Equal(blocked, rules.GetSpeedPercent(m, rules.IndexOfTerrain("blocked")));
            Assert.Equal(shallow, rules.GetSpeedPercent(m, rules.IndexOfTerrain("shallow_water")));
            Assert.Equal(deep, rules.GetSpeedPercent(m, rules.IndexOfTerrain("deep_water")));
            Assert.Equal(shallow > 0, rules.IsPassable(m, rules.IndexOfTerrain("shallow_water")));
        }

        /// <summary>
        /// Hledání cesty (a tedy oblasti dosažitelnosti) mají ground, naval
        /// a hybrid; air letí přímo. Znaky terénu jsou jednoznačné.
        /// </summary>
        [Fact]
        public void RealData_PathfindingFlagsAndSymbols()
        {
            MovementRules rules = TestMaps.Data.Movement;
            Assert.True(rules.MovementTypes[rules.IndexOfMovement("ground")].UsesPathfinding);
            Assert.True(rules.MovementTypes[rules.IndexOfMovement("naval")].UsesPathfinding);
            Assert.True(rules.MovementTypes[rules.IndexOfMovement("hybrid")].UsesPathfinding);
            Assert.False(rules.MovementTypes[rules.IndexOfMovement("air")].UsesPathfinding);

            Assert.True(rules.TryGetTerrainBySymbol('#', out int blocked));
            Assert.Equal("blocked", rules.TerrainTypes[blocked].Id);
            Assert.False(rules.TryGetTerrainBySymbol('?', out _));
            Assert.False(rules.TryGetTerrainBySymbol('ž', out _));   // mimo ASCII – nesmí spadnout
            Assert.Equal(-1, rules.IndexOfMovement("swimming"));
        }

        /// <summary>
        /// Následování (úkol 5.5, PROVIZORNÍ): skutečná data mají zastavení u cíle
        /// 2 dlaždice, opětovný rozchod nad 4 dlaždicemi a přeplánování po 10 krocích.
        /// Hodnoty jsou ze zadání – test drží data a zadání ve shodě.
        /// </summary>
        [Fact]
        public void RealData_FollowDistances()
        {
            MovementRules rules = TestMaps.Data.Movement;
            Assert.Equal(Rts.Sim.Core.Fix.FromInt(2), rules.FollowDistance);
            Assert.Equal(Rts.Sim.Core.Fix.FromInt(4), rules.FollowResumeDistance);
            Assert.Equal(10, rules.FollowRepathIntervalTicks);
        }

        /// <summary>
        /// <c>resume_tiles</c> musí být větší než <c>distance_tiles</c>: bez mezery
        /// (hystereze) by jednotka na hranici kmitala „stůj–jdi“. Rovnost se odmítne.
        /// </summary>
        [Fact]
        public void FollowResumeNotAboveDistance_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["follow"]!["resume_tiles"] = 2);
            data.AssertError(MovementFile, "resume_tiles", "musí být větší než distance_tiles");
        }

        /// <summary>Sekce <c>follow</c> je povinná jako ostatní sekce pohybu (překlep se nepřehlédne).</summary>
        [Fact]
        public void MissingFollowSection_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root.AsObject().Remove("follow"));
            data.AssertError(MovementFile, "follow", string.Empty);
        }

        /// <summary>Všechny stávající jednotky prototypu jsou pozemní (zadání úkolu 2.2).</summary>
        [Fact]
        public void AllPrototypeUnits_AreGround()
        {
            foreach (UnitDef unit in TestMaps.Data.Units)
            {
                Assert.Equal("ground", unit.MovementType);
            }
        }

        /// <summary>
        /// Chybějící buňka tabulky je chyba, ne tichá nula – jinak by překlep
        /// v id terénu udělal z části mapy neprůchozí zeď.
        /// </summary>
        [Fact]
        public void MissingTableCell_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["speed_percent"]!["ground"]!.AsObject().Remove("shallow_water"));
            data.AssertError(MovementFile, "shallow_water", "chybí násobitel");
        }

        /// <summary>Chybějící řádek pro způsob pohybu je chyba.</summary>
        [Fact]
        public void MissingTableRow_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["speed_percent"]!.AsObject().Remove("naval"));
            data.AssertError(MovementFile, "chybí řádek", "naval");
        }

        /// <summary>
        /// Pravidlo C v datech: minimální šířka průchodu je 2 dlaždice pro
        /// pozemní pohyb (CLAUDE.md, sekce Pohyb – konstanta MinPassageWidth).
        /// </summary>
        [Fact]
        public void RealData_MinPassageWidthIsTwoForGround()
        {
            MovementRules rules = TestMaps.Data.Movement;
            Assert.Equal("ground", rules.MovementTypes[rules.PassageMovementIndex].Id);
            Assert.Equal(2, rules.MinPassageWidth);
        }

        /// <summary>Kontrola šířky průchodu pro neznámý nebo létající způsob pohybu je chyba v datech.</summary>
        [Theory]
        [InlineData("groundd", "není mezi movement_types")]
        [InlineData("air", "terén neomezuje")]
        public void InvalidPassageMovement_IsRejected(string movement, string message)
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["min_passage_width"]!["movement"] = movement);
            data.AssertError(MovementFile, "min_passage_width", message);
        }

        /// <summary>Nulová šířka průchodu nedává smysl a je chyba.</summary>
        [Fact]
        public void ZeroPassageWidth_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["min_passage_width"]!["tiles"] = 0);
            data.AssertError(MovementFile, "min_passage_width", "tiles");
        }

        /// <summary>Řádek tabulky pro neznámý způsob pohybu (překlep) je chyba.</summary>
        [Fact]
        public void UnknownMovementRow_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["speed_percent"]!["navall"] = JsonNode.Parse("{\"land\":0,\"blocked\":0,\"shallow_water\":100,\"deep_water\":100}"));
            data.AssertError(MovementFile, "navall", "není mezi movement_types");
        }

        /// <summary>Záporný násobitel rychlosti je chyba (neprůchozí se píše 0).</summary>
        [Fact]
        public void NegativePercent_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["speed_percent"]!["ground"]!["land"] = -10);
            data.AssertError(MovementFile, "land", "mimo povolený rozsah");
        }

        /// <summary>
        /// Dva terény se stejným znakem by udělaly textovou mapu nejednoznačnou.
        /// </summary>
        [Fact]
        public void DuplicateSymbol_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["terrain_types"]![1]!["symbol"] = ".");
            data.AssertError(MovementFile, "znak \".\"");
        }

        /// <summary>
        /// „[“ jako znak terénu je zakázaný – řádek mřížky začínající „[“
        /// by se spletl s hlavičkou sekce. Stejně tak víc znaků nebo mezera.
        /// </summary>
        [Theory]
        [InlineData("[")]
        [InlineData("ab")]
        [InlineData(" ")]
        [InlineData("č")]
        public void InvalidSymbol_IsRejected(string symbol)
        {
            using var data = new DataFixture();
            data.Edit(MovementFile, root => root["terrain_types"]![0]!["symbol"] = symbol);
            data.AssertError(MovementFile, "symbol", "viditelný znak ASCII");
        }

        /// <summary>Jednotka bez <c>movement_type</c> se nenačte (pole je povinné).</summary>
        [Fact]
        public void UnitWithoutMovementType_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit.Remove("movement_type"));
            data.AssertError(ElfArcher, "movement_type", "chybí povinné pole");
        }

        /// <summary>
        /// Odkaz na neexistující způsob pohybu odhalí druhá fáze validace
        /// (odkazy mezi soubory).
        /// </summary>
        [Fact]
        public void UnitWithUnknownMovementType_IsRejected()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["movement_type"] = "teleport");
            data.AssertError(ElfArcher, "movement_type", "neznámý způsob pohybu \"teleport\"");
        }

        /// <summary>Bez <c>movement.json</c> se hra nespustí.</summary>
        [Fact]
        public void MissingMovementFile_IsRejected()
        {
            using var data = new DataFixture();
            data.Delete(MovementFile);
            data.AssertError(MovementFile, "soubor chybí");
        }
    }
}
