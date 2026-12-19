using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems.Combat;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Data souboje (úkol 5.1): pole <c>attack_style</c> a výjimky cílů v jednotkách,
    /// nastavení v <c>combat.json</c>, vzorec poškození a tabulka „Cíle útoku“.
    /// </summary>
    public class CombatDataTests
    {
        /// <summary>
        /// Všechny jednotky v /data mají styl útoku odpovídající roli (bojovník zblízka,
        /// střelec na dálku, stavitel zblízka) a dostřel nejvýš dohled.
        /// Proč: zadání 5.1 „doplň všem jednotkám pole attack_style“ – a dostřel
        /// za hranicí dohledu by znamenal útok na to, co jednotka nevidí.
        /// </summary>
        [Fact]
        public void AllUnits_HaveAttackStyleMatchingRole_AndRangeWithinSight()
        {
            foreach (UnitDef unit in TestMaps.Data.Units)
            {
                AttackStyle expected = unit.Role == UnitRole.Ranged ? AttackStyle.Ranged : AttackStyle.Melee;
                Assert.True(expected == unit.AttackStyle, unit.Id + ": styl útoku " + unit.AttackStyle + ", čekán " + expected + ".");
                Assert.True(unit.AttackRange <= unit.SightRange, unit.Id + ": dostřel je větší než dohled.");
                Assert.Null(unit.CanTargetAirOverride);
                Assert.Null(unit.CanTargetGroundOverride);
            }
        }

        /// <summary>Chybějící nebo neznámý <c>attack_style</c> zastaví načtení dat (chyba dat = chyba startu).</summary>
        [Theory]
        [InlineData("missing")]
        [InlineData("unknown")]
        public void AttackStyle_MissingOrUnknown_IsError(string variant)
        {
            using var fixture = new DataFixture();
            fixture.Edit("races/elves/units/elves_warrior.json", unit =>
            {
                if (variant == "missing")
                {
                    unit.Remove("attack_style");
                }
                else
                {
                    unit["attack_style"] = "magic";
                }
            });

            fixture.AssertError("elves_warrior.json", "attack_style");
        }

        /// <summary>Dostřel větší než dohled je chyba dat (útok by prozrazoval mlhu).</summary>
        [Fact]
        public void AttackRange_AboveSightRange_IsError()
        {
            using var fixture = new DataFixture();
            fixture.Edit("races/elves/units/elves_archer.json", unit => unit["attack_range"] = 11);
            fixture.AssertError("elves_archer.json", "attack_range nesmí být větší než sight_range");
        }

        /// <summary>
        /// Nastavení souboje z combat.json: životy stavby 10 % (rozhodnuto 12/2026),
        /// limit pronásledování 8 dlaždic a interval přeplánování 10 kroků (PROVIZORNÍ).
        /// </summary>
        [Fact]
        public void CombatJson_Settings_AreLoaded()
        {
            CombatRules rules = TestMaps.Data.Combat;
            Assert.Equal(10, rules.ConstructionStartHpPercent);
            Assert.Equal(Fix.FromInt(8), rules.AutoChaseDistance);
            Assert.Equal(10, rules.RepathIntervalTicks);
        }

        /// <summary>
        /// Vzorec poškození: max(minimum, damage × násobitel / 100 − armor), celočíselně.
        /// Čísla z /data: elfí bojovník (22 normal) proti těžkému brnění 4 → 22 − 4 = 18;
        /// elfí střelec (18 pierce) proti těžkému brnění 4 → 18 × 50 % = 9 − 4 = 5;
        /// proti opevnění 5 → 18 × 35 % = 6 (6,3 dolů) − 5 = 1; stavitel (6 normal)
        /// proti opevnění 5 → 3 − 5 &lt; 1 → minimum 1.
        /// </summary>
        [Theory]
        [InlineData(22, "normal", 4, "heavy", 18)]
        [InlineData(18, "pierce", 4, "heavy", 5)]
        [InlineData(18, "pierce", 5, "fortified", 1)]
        [InlineData(6, "normal", 5, "fortified", 1)]
        [InlineData(18, "pierce", 1, "light", 26)]
        public void ComputeDamage_UsesMultiplierArmorAndMinimum(int damage, string attackType, int armor, string armorType, int expected)
        {
            Assert.Equal(expected, TestMaps.Data.Combat.ComputeDamage(damage, attackType, armor, armorType));
        }

        /// <summary>
        /// Tabulka „Cíle útoku“ z CLAUDE.md – všechny čtyři řádky, oba sloupce, na
        /// skutečných i testovacích jednotkách (pozemní bojovník a střelec z /data,
        /// letec zblízka a na dálku jen z testovacích dat).
        /// </summary>
        [Theory]
        [InlineData("elves_warrior", true, false)]
        [InlineData("elves_archer", true, true)]
        [InlineData(CombatWorld.AirMelee, false, true)]
        [InlineData(CombatWorld.AirRanged, true, true)]
        public void TargetTable_AllFourRows(string unitId, bool ground, bool air)
        {
            UnitDef unit = CombatWorld.Unit(unitId);
            bool attackerIsAir = CombatWorld.Data.Movement.MovementTypes[CombatWorld.Data.Movement.IndexOfMovement(unit.MovementType)].UsesPathfinding == false;
            Assert.Equal(ground, TargetRules.CanTarget(unit, attackerIsAir, targetIsAir: false));
            Assert.Equal(air, TargetRules.CanTarget(unit, attackerIsAir, targetIsAir: true));
        }

        /// <summary>
        /// Výjimky <c>can_target_air</c> / <c>can_target_ground</c> přepíšou pravidlo:
        /// pozemní jednotka zblízka smí na letce, střelec bez pozemních cílů ne na zem.
        /// Jednotka s poškozením 0 neútočí vůbec.
        /// </summary>
        [Fact]
        public void TargetOverrides_ReplaceTheRule()
        {
            Assert.True(TargetRules.CanTarget(CombatWorld.Unit(CombatWorld.AntiAirMelee), attackerIsAir: false, targetIsAir: true));
            Assert.True(TargetRules.CanTarget(CombatWorld.Unit(CombatWorld.AntiAirMelee), attackerIsAir: false, targetIsAir: false));
            Assert.False(TargetRules.CanTarget(CombatWorld.Unit(CombatWorld.NoGroundRanged), attackerIsAir: false, targetIsAir: false));
            Assert.True(TargetRules.CanTarget(CombatWorld.Unit(CombatWorld.NoGroundRanged), attackerIsAir: false, targetIsAir: true));
            Assert.False(TargetRules.CanTarget(CombatWorld.Unit(CombatWorld.Dummy), attackerIsAir: false, targetIsAir: false));
        }
    }
}
