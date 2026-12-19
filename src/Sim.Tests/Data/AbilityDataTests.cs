using System.Text.Json.Nodes;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy formátu schopností. Skutečná data zatím žádnou schopnost
    /// nemají (které jednotky ras je dostanou, rozhodne vývojář), proto testy
    /// vytvoří testovací schopnosti v kopii dat. Úkol 5.2 přidal <c>mana_cost</c>,
    /// <c>interval</c>, efekt <c>evade</c>, manu jednotek a kontrolu kombinací,
    /// které simulace umí.
    /// </summary>
    public class AbilityDataTests
    {
        private const string ElfArcher = "races/elves/units/elves_archer.json";

        /// <summary>
        /// Testovací schopnost se všemi druhy efektů formátu. Formát ji přečte,
        /// ale simulace zatím umí jen část kombinací – validace zbytek nahlásí.
        /// </summary>
        private const string ValidAbility = @"{
  ""id"": ""test_volley"",
  ""name"": ""Testovací salva"",
  ""description"": ""Ukázka všech druhů efektů."",
  ""type"": ""active"",
  ""cooldown"": 300,
  ""mana_cost"": 25,
  ""cost"": { ""food"": 10, ""dragonglass"": 1 },
  ""range"": 8,
  ""effects"": [
    { ""type"": ""damage"", ""amount"": 30, ""damage_type"": ""magic"", ""radius"": ""3/2"" },
    { ""type"": ""heal"", ""amount"": 20 },
    { ""type"": ""buff"", ""stat"": ""move_speed"", ""percent"": 20, ""duration"": 100 },
    { ""type"": ""debuff"", ""stat"": ""armor"", ""percent"": 50, ""duration"": 50, ""radius"": 4 },
    { ""type"": ""summon"", ""unit"": ""elves_warrior"", ""count"": 2, ""duration"": 0 }
  ]
}";

        /// <summary>Aura léčení ve formátu úkolu 5.2.</summary>
        private const string AuraAbility = @"{
  ""id"": ""test_aura"", ""name"": ""Aura"", ""description"": ""-"",
  ""type"": ""aura"", ""cooldown"": 0, ""mana_cost"": 0, ""cost"": {}, ""range"": 5,
  ""effects"": [ { ""type"": ""heal"", ""amount"": 1, ""interval"": 10 } ]
}";

        /// <summary>Vyhnutí ve formátu úkolu 5.2.</summary>
        private const string EvadeAbility = @"{
  ""id"": ""test_evade"", ""name"": ""Vyhnutí"", ""description"": ""-"",
  ""type"": ""passive"", ""cooldown"": 0, ""mana_cost"": 0, ""cost"": {}, ""range"": 0,
  ""effects"": [ { ""type"": ""evade"", ""chance_percent"": 20 } ]
}";

        /// <summary>Magická střela ve formátu úkolu 5.2.</summary>
        private const string MissileAbility = @"{
  ""id"": ""test_missile"", ""name"": ""Střela"", ""description"": ""-"",
  ""type"": ""active"", ""cooldown"": 50, ""mana_cost"": 30, ""cost"": { ""dragonglass"": 1 }, ""range"": 6,
  ""effects"": [ { ""type"": ""damage"", ""amount"": 40, ""damage_type"": ""magic"" } ]
}";

        /// <summary>
        /// Tři podporované druhy schopností (aura + léčení, pasivní + vyhnutí, aktivní
        /// + poškození) se načtou se všemi poli; jednotka s manou je smí mít a dostane
        /// propojené definice ve stejném pořadí jako v datech. Proč: simulace čte
        /// schopnosti přes <see cref="UnitDef.AbilityDefs"/> – pořadí je index cooldownu.
        /// </summary>
        [Fact]
        public void SupportedAbilities_AreLoadedAndLinkedToUnit()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_aura.json", AuraAbility);
            data.Write("abilities/test_evade.json", EvadeAbility);
            data.Write("abilities/test_missile.json", MissileAbility);
            data.Edit(ElfArcher, unit =>
            {
                unit["abilities"] = new JsonArray("test_missile", "test_aura", "test_evade");
                unit["max_mana"] = 100;
                unit["mana_regen"] = "1/2";
            });

            GameData loaded = data.Load();
            AbilityDef aura = loaded.GetAbility("test_aura");
            AbilityDef evade = loaded.GetAbility("test_evade");
            AbilityDef missile = loaded.GetAbility("test_missile");

            Assert.Equal(AbilityType.Aura, aura.Type);
            Assert.Equal(1, aura.Effects[0].Amount);
            Assert.Equal(10, aura.Effects[0].Interval);
            Assert.Equal(Fix.FromInt(5), aura.Range);
            Assert.Equal(AbilityEffectType.Evade, evade.Effects[0].Type);
            Assert.Equal(20, evade.Effects[0].ChancePercent);
            Assert.Equal(30, missile.ManaCost);
            Assert.Equal(50, missile.Cooldown);
            Assert.Equal("magic", missile.Effects[0].DamageType);
            Assert.Single(missile.Cost);

            UnitDef archer = loaded.GetUnit("elves_archer");
            Assert.Equal(100, archer.MaxMana);
            Assert.Equal(Fix.Half, archer.ManaRegen);
            Assert.Equal(new[] { missile, aura, evade }, archer.AbilityDefs);
            Assert.Equal(1, archer.IndexOfAbility("test_aura"));
            Assert.Equal(-1, archer.IndexOfAbility("nic"));
        }

        /// <summary>
        /// Skutečné jednotky ras mají manu 0 (zatím žádná nekouzlí) a žádné schopnosti –
        /// zadání 5.2: které jednotky schopnosti dostanou, rozhodne vývojář později.
        /// </summary>
        [Fact]
        public void RealUnits_HaveZeroMana_AndNoAbilities()
        {
            GameData loaded = GameDataLoader.Load(RepoPaths.DataDirectory);
            foreach (UnitDef unit in loaded.Units)
            {
                Assert.Equal(0, unit.MaxMana);
                Assert.Equal(Fix.Zero, unit.ManaRegen);
                Assert.Empty(unit.AbilityDefs);
            }
        }

        /// <summary>
        /// Ukázka všech druhů efektů se přečte (formát je obecný), ale validace nahlásí
        /// kombinace, které simulace zatím neumí: víc efektů, léčení / buff / debuff /
        /// vyvolání u aktivní schopnosti, plošný účinek. Proč: schopnost, která by ve hře
        /// tiše nic nedělala, je horší než chyba při startu.
        /// </summary>
        [Fact]
        public void UnsupportedEffectCombinations_AreReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_volley.json", ValidAbility);

            GameDataException exception = data.AssertError("abilities/test_volley.json", "jen jeden efekt");
            Assert.Contains(exception.Errors, e => e.Contains("radius") && e.Contains("nepodporuje"));
            foreach (string effect in new[] { "heal", "buff", "debuff", "summon" })
            {
                Assert.Contains(exception.Errors, e => e.Contains("\"" + effect + "\"") && e.Contains("nepodporuje"));
            }
        }

        /// <summary>
        /// Aura musí mít interval léčení a poloměr; aura a pasivní schopnost působí
        /// trvale, takže nesmějí mít cooldown ani cenu.
        /// </summary>
        [Fact]
        public void AuraWithoutInterval_AndPermanentAbilityWithCost_AreReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_aura.json", AuraAbility.Replace(", \"interval\": 10", string.Empty).Replace("\"range\": 5", "\"range\": 0"));
            data.Write("abilities/test_evade.json", EvadeAbility.Replace("\"mana_cost\": 0", "\"mana_cost\": 5"));

            GameDataException exception = data.AssertError("abilities/test_aura.json", "interval");
            Assert.Contains(exception.Errors, e => e.Contains("test_aura") && e.Contains("poloměr"));
            Assert.Contains(exception.Errors, e => e.Contains("test_evade") && e.Contains("mana_cost"));
        }

        /// <summary>
        /// Jednotka nesmí mít aktivní schopnost, kterou nikdy nesešle (cena v maně nad
        /// <c>max_mana</c>), ani schopnost s dosahem za hranicí svého dohledu (stejné
        /// pravidlo jako <c>attack_range</c> ≤ <c>sight_range</c>).
        /// </summary>
        [Fact]
        public void UnitThatCannotCastItsAbility_IsReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_missile.json", MissileAbility.Replace("\"range\": 6", "\"range\": 20"));
            data.Edit(ElfArcher, unit =>
            {
                unit["abilities"] = new JsonArray("test_missile");
                unit["max_mana"] = 10;
            });

            GameDataException exception = data.AssertError(ElfArcher, "test_missile", "max_mana");
            Assert.Contains(exception.Errors, e => e.Contains(ElfArcher) && e.Contains("sight_range"));
        }

        /// <summary>Šance vyhnutí musí být 1–100 %, mana jednotky nezáporná.</summary>
        [Fact]
        public void EvadeChanceAndManaOutOfRange_AreReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_evade.json", EvadeAbility.Replace("20", "150"));
            data.Edit(ElfArcher, unit => unit["max_mana"] = -1);

            GameDataException exception = data.AssertError("abilities/test_evade.json", "chance_percent");
            Assert.Contains(exception.Errors, e => e.Contains(ElfArcher) && e.Contains("max_mana"));
        }

        /// <summary>Odkaz jednotky na neexistující schopnost je chyba.</summary>
        [Fact]
        public void UnitReferencingUnknownAbility_IsReported()
        {
            using var data = new DataFixture();
            data.Edit(ElfArcher, unit => unit["abilities"] = new JsonArray("fireball"));
            data.AssertError(ElfArcher, "abilities", "fireball");
        }

        /// <summary>Neznámý druh efektu – hláška vypíše povolené druhy.</summary>
        [Fact]
        public void UnknownEffectType_IsReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_volley.json", ValidAbility.Replace("\"heal\"", "\"teleport\""));
            data.AssertError("abilities/test_volley.json", "effects[1]", "teleport", "damage, heal");
        }

        /// <summary>
        /// Pole, které daný druh efektu nepoužívá, je chyba (např. <c>stat</c>
        /// u poškození) – autor dat by si myslel, že něco nastavil, a nestalo by se nic.
        /// </summary>
        [Fact]
        public void FieldNotUsedByEffectType_IsReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_volley.json", ValidAbility.Replace("\"amount\": 20 }", "\"amount\": 20, \"stat\": \"armor\" }"));
            data.AssertError("abilities/test_volley.json", "effects[1]", "stat", "neznámé pole");
        }

        /// <summary>Vyvolání neexistující jednotky a poškození neznámého typu jsou chyby odkazů.</summary>
        [Fact]
        public void BrokenEffectReferences_AreReported()
        {
            using var data = new DataFixture();
            string broken = ValidAbility.Replace("\"elves_warrior\"", "\"elves_dragon\"").Replace("\"magic\"", "\"fire\"");
            data.Write("abilities/test_volley.json", broken);

            GameDataException exception = data.AssertError("abilities/test_volley.json", "elves_dragon");
            Assert.Contains(exception.Errors, e => e.Contains("damage_type") && e.Contains("fire"));
        }

        /// <summary>Schopnost bez efektů nedává smysl.</summary>
        [Fact]
        public void AbilityWithoutEffects_IsReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_empty.json", @"{
  ""id"": ""test_empty"", ""name"": ""Nic"", ""description"": ""-"",
  ""type"": ""passive"", ""cooldown"": 0, ""cost"": {}, ""range"": 0, ""effects"": []
}");
            data.AssertError("abilities/test_empty.json", "effects", "aspoň jeden");
        }

        /// <summary>Id schopnosti se nesmí shodovat s id jednotky ani budovy.</summary>
        [Fact]
        public void AbilityIdCollidingWithUnit_IsReported()
        {
            using var data = new DataFixture();
            data.Write("abilities/elves_archer.json", ValidAbility.Replace("\"test_volley\"", "\"elves_archer\""));
            data.AssertError("abilities/elves_archer.json", "už používá");
        }
    }
}
