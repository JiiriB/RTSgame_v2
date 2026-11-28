using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy SKUTEČNÝCH dat v <c>data/</c>: načtou se bez chyb a odpovídají
    /// specifikaci prototypu z CLAUDE.md (sekce 4). Konkrétní čísla (zástupné
    /// hodnoty) se netestují – jen pravidla, která platí bez ohledu na vyvážení.
    /// </summary>
    public class GameDataContentTests
    {
        private static readonly Lazy<GameData> Data = new Lazy<GameData>(() => GameDataLoader.Load(RepoPaths.DataDirectory));

        /// <summary>Rasy prototypu podle CLAUDE.md.</summary>
        private const string Elves = "elves";

        /// <summary>Rasy prototypu podle CLAUDE.md.</summary>
        private const string Undead = "undead";

        /// <summary>
        /// Skutečná data se načtou bez jediné chyby. Nejdůležitější test dat:
        /// když spadne, hra by se nespustila.
        /// </summary>
        [Fact]
        public void RealData_LoadsWithoutErrors()
        {
            GameData data = Data.Value;
            Assert.NotEmpty(data.Units);
            Assert.NotEmpty(data.Buildings);
        }

        /// <summary>Šest surovin z CLAUDE.md, v pořadí tabulky (pořadí zobrazení v HUD).</summary>
        [Fact]
        public void Resources_AreTheSixFromSpecificationInOrder()
        {
            string[] expected = { "wealth", "wood", "stone", "steel", "dragonglass", "food" };
            Assert.Equal(expected, Data.Value.Resources.Select(r => r.Id));
        }

        /// <summary>
        /// Prototyp má právě dvě rasy a každá stejnou strukturu: stavitel,
        /// bojovník zblízka, střelec; hlavní budova (sklad, výroba stavitelů)
        /// a kasárna (výroba bojovníků a střelců).
        /// </summary>
        [Theory]
        [InlineData(Elves)]
        [InlineData(Undead)]
        public void EachRace_HasPrototypeStructure(string raceId)
        {
            GameData data = Data.Value;
            RaceDef race = data.GetRace(raceId);
            List<UnitDef> units = data.GetUnitsOfRace(raceId);

            Assert.Equal(3, units.Count);
            UnitDef builder = Assert.Single(units, u => u.Role == UnitRole.Builder);
            UnitDef melee = Assert.Single(units, u => u.Role == UnitRole.Melee);
            UnitDef ranged = Assert.Single(units, u => u.Role == UnitRole.Ranged);
            Assert.Equal(race.Builder, builder.Id);

            List<BuildingDef> buildings = data.GetBuildingsOfRace(raceId);
            Assert.Equal(2, buildings.Count);

            BuildingDef main = data.GetBuilding(race.MainBuilding);
            Assert.True(main.IsResourceDropOff);
            Assert.Equal(new[] { builder.Id }, main.Produces);

            BuildingDef barracks = Assert.Single(buildings, b => b.Id != main.Id);
            Assert.False(barracks.IsResourceDropOff);
            Assert.Equal(new[] { melee.Id, ranged.Id }.OrderBy(id => id, StringComparer.Ordinal), barracks.Produces.OrderBy(id => id, StringComparer.Ordinal));

            // Stavitel umí postavit obě budovy své rasy.
            Assert.Equal(buildings.Select(b => b.Id).OrderBy(id => id, StringComparer.Ordinal), builder.CanBuild.OrderBy(id => id, StringComparer.Ordinal));
        }

        /// <summary>CLAUDE.md: elfové mají populaci 2, nemrtví populaci 1 – u všech jednotek.</summary>
        [Fact]
        public void Population_ElvesTwo_UndeadOne()
        {
            Assert.All(Data.Value.GetUnitsOfRace(Elves), u => Assert.Equal(2, u.Population));
            Assert.All(Data.Value.GetUnitsOfRace(Undead), u => Assert.Equal(1, u.Population));
        }

        /// <summary>
        /// CLAUDE.md: elfové „kvalitnější a dražší“, nemrtví „slabší a levnější“.
        /// Pro každou roli porovná elfí a nemrtvou jednotku: elfí má víc životů,
        /// víc poškození a je dražší (součet ceny). Hlídá, aby při ladění čísel
        /// nevznikl omylem opak zamýšleného charakteru ras.
        /// </summary>
        [Theory]
        [InlineData(UnitRole.Builder)]
        [InlineData(UnitRole.Melee)]
        [InlineData(UnitRole.Ranged)]
        public void ElfUnits_AreStrongerAndMoreExpensiveThanUndead(UnitRole role)
        {
            UnitDef elf = Data.Value.GetUnitsOfRace(Elves).Single(u => u.Role == role);
            UnitDef undead = Data.Value.GetUnitsOfRace(Undead).Single(u => u.Role == role);

            Assert.True(elf.MaxHp > undead.MaxHp, "životy");
            Assert.True(elf.Damage > undead.Damage, "poškození");
            Assert.True(TotalCost(elf) > TotalCost(undead), "cena");
        }

        /// <summary>
        /// Tabulka násobitelů je úplná (každý útok × každé brnění)
        /// a minimální poškození je 1 (CLAUDE.md: „minimálně 1“).
        /// </summary>
        [Fact]
        public void CombatRules_TableIsCompleteAndMinimumDamageIsOne()
        {
            CombatRules combat = Data.Value.Combat;
            Assert.Equal(1, combat.MinimumDamage);

            foreach (CombatTypeDef attack in combat.AttackTypes)
            {
                foreach (CombatTypeDef armor in combat.ArmorTypes)
                {
                    Assert.InRange(combat.GetMultiplierPercent(attack.Id, armor.Id), 0, DataLimits.MaxPercent);
                }
            }
        }

        /// <summary>
        /// Zlomky z JSON se převedou přesně na <see cref="Fix"/> („3/10“ → 3/10 dlaždice).
        /// </summary>
        [Fact]
        public void FractionValues_AreParsedToFix()
        {
            UnitDef builder = Data.Value.GetUnit("elves_builder");
            Assert.Equal(Fix.FromFraction(3, 10), builder.MoveSpeed);
            Assert.Equal(Fix.FromFraction(1, 10), builder.HpRegen);
            Assert.Equal(Fix.FromInt(1), builder.AttackRange);
        }

        /// <summary>
        /// Všechny seznamy jsou seřazené podle id (ordinal) – pevné pořadí
        /// iterace nezávislé na souborovém systému (CLAUDE.md, sekce 1).
        /// </summary>
        [Fact]
        public void Collections_AreSortedById()
        {
            AssertSorted(Data.Value.Units.Select(u => u.Id));
            AssertSorted(Data.Value.Buildings.Select(b => b.Id));
            AssertSorted(Data.Value.Races.Select(r => r.Id));
            AssertSorted(Data.Value.Abilities.Select(a => a.Id));
            Assert.All(Data.Value.Units, u => AssertSorted(u.Cost.Select(c => c.ResourceId)));
        }

        private static int TotalCost(UnitDef unit) => unit.Cost.Sum(c => c.Amount);

        private static void AssertSorted(IEnumerable<string> ids)
        {
            string[] actual = ids.ToArray();
            string[] sorted = actual.OrderBy(id => id, StringComparer.Ordinal).ToArray();
            Assert.Equal(sorted, actual);
        }
    }
}
