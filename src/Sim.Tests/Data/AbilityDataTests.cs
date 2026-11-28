using System.Text.Json.Nodes;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Tests.Support;
using Xunit;

namespace Rts.Sim.Tests.Data
{
    /// <summary>
    /// Testy formátu schopností. Skutečná data zatím žádnou schopnost
    /// nemají (navrhnou se v úkolu 5.2), proto testy vytvoří testovací
    /// schopnosti v kopii dat.
    /// </summary>
    public class AbilityDataTests
    {
        private const string ElfArcher = "races/elves/units/elves_archer.json";

        /// <summary>Testovací schopnost se všemi druhy efektů.</summary>
        private const string ValidAbility = @"{
  ""id"": ""test_volley"",
  ""name"": ""Testovací salva"",
  ""description"": ""Ukázka všech druhů efektů."",
  ""type"": ""active"",
  ""cooldown"": 300,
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

        /// <summary>
        /// Platná schopnost se načte se všemi poli a jednotka na ni může odkazovat.
        /// Ověřuje celý formát z <c>data/abilities/README.md</c>.
        /// </summary>
        [Fact]
        public void ValidAbility_IsLoadedWithAllEffects()
        {
            using var data = new DataFixture();
            data.Write("abilities/test_volley.json", ValidAbility);
            data.Edit(ElfArcher, unit => unit["abilities"] = new JsonArray("test_volley"));

            GameData loaded = data.Load();
            AbilityDef ability = loaded.GetAbility("test_volley");

            Assert.Equal(AbilityType.Active, ability.Type);
            Assert.Equal(300, ability.Cooldown);
            Assert.Equal(Fix.FromInt(8), ability.Range);
            Assert.Equal(2, ability.Cost.Count);
            Assert.Equal(5, ability.Effects.Count);

            Assert.Equal(AbilityEffectType.Damage, ability.Effects[0].Type);
            Assert.Equal("magic", ability.Effects[0].DamageType);
            Assert.Equal(Fix.FromFraction(3, 2), ability.Effects[0].Radius);
            Assert.Equal(AbilityEffectType.Heal, ability.Effects[1].Type);
            Assert.Equal(Fix.Zero, ability.Effects[1].Radius);
            Assert.Equal(StatType.MoveSpeed, ability.Effects[2].Stat);
            Assert.Equal(AbilityEffectType.Debuff, ability.Effects[3].Type);
            Assert.Equal("elves_warrior", ability.Effects[4].SummonUnit);
            Assert.Equal(2, ability.Effects[4].Count);

            Assert.Equal(new[] { "test_volley" }, loaded.GetUnit("elves_archer").Abilities);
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
