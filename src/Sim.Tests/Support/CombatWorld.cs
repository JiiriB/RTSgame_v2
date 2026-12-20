using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Pomůcka pro testy souboje (úkol 5.1): skutečná herní data doplněná
    /// o DOČASNÉ TESTOVACÍ JEDNOTKY (jen v kopii dat, ne v <c>/data</c>) a zápas
    /// na prázdné mapě 128 × 128.
    /// </summary>
    /// <remarks>
    /// Testovací jednotky (všechny rasy elfů, aby prošla validace dat):
    /// <list type="bullet">
    /// <item><see cref="AirMelee"/>, <see cref="AirRanged"/> – letci zblízka a na dálku
    /// (zadání 5.1: „letecká zblízka, letecká na dálku“) pro řádky tabulky „Cíle útoku“;</item>
    /// <item><see cref="AntiAirMelee"/>, <see cref="NoGroundRanged"/> – výjimky
    /// <c>can_target_air</c> / <c>can_target_ground</c>;</item>
    /// <item><see cref="Dummy"/> – terč: bez útoku (poškození 0), bez regenerace,
    /// těžké brnění 4 – přesné počty poškození bez šumu;</item>
    /// <item><see cref="Glass"/> – „skleněné dělo“: zabije jednou ranou a jednou
    /// ranou zemře – test současnosti útoků.</item>
    /// </list>
    /// Úkol 5.2 – testovací schopnosti (<see cref="HealingAura"/>, <see cref="Evasion"/>,
    /// <see cref="MagicMissile"/>) a jednotky, které je mají (zadání: „schopnosti 1–3
    /// dej v testech testovacím jednotkám“; které jednotky ras je dostanou ve hře,
    /// rozhodne vývojář):
    /// <list type="bullet">
    /// <item><see cref="Healer"/> – terč s Aurou léčení (bez útoku);</item>
    /// <item><see cref="Evader"/> – terč s Vyhnutím (bez útoku, 100 000 životů);</item>
    /// <item><see cref="EvadingHealer"/> – terč s aurou i vyhnutím (100 000 životů);</item>
    /// <item><see cref="Mage"/> – mág s Magickou střelou a manou, bez běžného útoku
    /// (poškození 0) – počítá se jen střela;</item>
    /// <item><see cref="PoorMage"/> – mág, který na střelu nikdy nemá dost many (test „bez many“).</item>
    /// </list>
    /// Úkol 5.4 – výroba s bodem shromáždění: skutečný bojovník stojí ocel (na startu 0),
    /// proto <see cref="TestBarracks"/> vyrábí levné <see cref="Fighter"/> (zblízka)
    /// a <see cref="Shooter"/> (na dálku, dostřel 6) za 100 bohatství a 100 kroků;
    /// silná rána (200) zničí budovu za pár úderů.
    /// </remarks>
    public static class CombatWorld
    {
        /// <summary>Strana testovací mapy.</summary>
        public const int Size = 128;

        /// <summary>Testovací letec zblízka.</summary>
        public const string AirMelee = "elves_test_air_melee";

        /// <summary>Testovací letec na dálku.</summary>
        public const string AirRanged = "elves_test_air_ranged";

        /// <summary>Pozemní jednotka zblízka s výjimkou <c>can_target_air: true</c>.</summary>
        public const string AntiAirMelee = "elves_test_antiair_melee";

        /// <summary>Pozemní střelec s výjimkou <c>can_target_ground: false</c>.</summary>
        public const string NoGroundRanged = "elves_test_no_ground_ranged";

        /// <summary>Terč bez útoku a regenerace (500 životů, těžké brnění 4).</summary>
        public const string Dummy = "elves_test_dummy";

        /// <summary>Skleněné dělo: 10 životů, rána za 50, dostřel 5.</summary>
        public const string Glass = "elves_test_glass";

        /// <summary>Testovací bojovník zblízka (úkol 5.4): rána 200, rychlost 3/10.</summary>
        public const string Fighter = "elves_test_fighter";

        /// <summary>Testovací střelec (úkol 5.4): rána 200, dostřel 6.</summary>
        public const string Shooter = "elves_test_shooter";

        /// <summary>Testovací kasárna 3 × 3 (úkol 5.4): vyrábí <see cref="Fighter"/> a <see cref="Shooter"/>.</summary>
        public const string TestBarracks = "elves_test_barracks";

        /// <summary>Dostřel <see cref="Shooter"/> v dlaždicích.</summary>
        public const int ShooterRange = 6;

        /// <summary>Testovací aura: +1 HP každých 10 kroků spřáteleným jednotkám do 5 dlaždic.</summary>
        public const string HealingAura = "test_healing_aura";

        /// <summary>Testovací pasivní schopnost: 20% šance, že běžný útok mine.</summary>
        public const string Evasion = "test_evasion";

        /// <summary>Testovací aktivní schopnost: 40 magického poškození, 30 many, cooldown 50, dosah 6.</summary>
        public const string MagicMissile = "test_magic_missile";

        /// <summary>Terč s aurou léčení (500 životů, bez útoku a regenerace).</summary>
        public const string Healer = "elves_test_healer";

        /// <summary>Terč s vyhnutím (500 životů, lehké brnění 0, bez útoku).</summary>
        public const string Evader = "elves_test_evader";

        /// <summary>Terč s aurou léčení i vyhnutím.</summary>
        public const string EvadingHealer = "elves_test_evading_healer";

        /// <summary>Mág: mana 100, doplňování ½ za krok, Magická střela, bez běžného útoku.</summary>
        public const string Mage = "elves_test_mage";

        /// <summary>Mág bez doplňování many: maximum 30 = cena jedné střely, ale vzniká s 15 (50 %) – nikdy nesešle.</summary>
        public const string PoorMage = "elves_test_poor_mage";

        /// <summary>Životy terčů s vyhnutím – vydrží stovky úderů (statistika vyhnutí).</summary>
        public const int EvaderHp = 100_000;

        /// <summary>Poškození Magické střely v datech.</summary>
        public const int MissileDamage = 40;

        /// <summary>Cena Magické střely v maně.</summary>
        public const int MissileManaCost = 30;

        /// <summary>Cooldown Magické střely v krocích.</summary>
        public const int MissileCooldown = 50;

        /// <summary>Dosah Magické střely v dlaždicích.</summary>
        public const int MissileRange = 6;

        /// <summary>Maximální mana mága.</summary>
        public const int MageMaxMana = 100;

        private static readonly Lazy<GameData> LazyData = new Lazy<GameData>(LoadData);

        /// <summary>Herní data s testovacími jednotkami (načtená jednou pro všechny testy).</summary>
        public static GameData Data => LazyData.Value;

        /// <summary>Typ jednotky podle id (skutečné i testovací).</summary>
        public static UnitDef Unit(string id) => Data.GetUnit(id);

        /// <summary>
        /// Zápas na prázdné mapě 128 × 128 s hráči podle <paramref name="teams"/>
        /// (index = PlayerId, hodnota = tým). Sudí hráči jsou elfové, lichí nemrtví.
        /// Žádné budovy ani jednotky – test si je postaví sám.
        /// </summary>
        public static Simulation Create(ulong seed = 1, params int[] teams) => CreateWith("normal", seed, teams);

        /// <summary>Jako <see cref="Create"/>, ale s volbou startovních surovin (<c>low</c> / <c>normal</c> / <c>high</c>).</summary>
        public static Simulation CreateWith(string startingResources, ulong seed, params int[] teams)
        {
            return CreateOnTerrain((x, y) => '.', startingResources, seed, teams);
        }

        /// <summary>
        /// Zápas na mapě 128 × 128 s terénem podle <paramref name="terrain"/> (znak dlaždice,
        /// např. <c>'#'</c> = skála) – pro chodby a zdi (úkol 5.3).
        /// </summary>
        public static Simulation CreateOnTerrain(Func<int, int, char> terrain, string startingResources, ulong seed, params int[] teams)
        {
            if (teams.Length == 0)
            {
                teams = new[] { 0, 1 };
            }

            var map = new MapTextBuilder(Size, Size) { Terrain = terrain };
            map.Starts.Clear();
            for (int player = 0; player < teams.Length; player++)
            {
                map.Starts.Add(player + " " + (2 + (player * 10)) + " 2");
            }

            Map parsed = MapLoader.Parse(map.Build(), "combat.map", Data);
            var players = new List<PlayerSetup>();
            for (int player = 0; player < teams.Length; player++)
            {
                players.Add(new PlayerSetup(teams[player], player % 2 == 0 ? "elves" : "undead"));
            }

            return new Simulation(seed, parsed, Data, new MatchSettings(players, "normal", startingResources));
        }

        /// <summary>Vytvoří jednotku typu <paramref name="unitId"/> hráče <paramref name="owner"/> na středu dlaždice [x, y].</summary>
        public static Entity Spawn(this World world, int owner, string unitId, int x, int y)
        {
            return world.CreateUnit(owner, Unit(unitId), new TileCoord(x, y).Center);
        }

        /// <summary>Postaví hotovou budovu typu <paramref name="buildingId"/> hráče <paramref name="owner"/>.</summary>
        public static Building Place(this World world, int owner, string buildingId, int x, int y)
        {
            return world.CreateBuilding(owner, Data.GetBuilding(buildingId), new TileCoord(x, y));
        }

        /// <summary>Životy jednotky jako Fix (pro čitelnost testů).</summary>
        public static Fix Hp(this Entity unit) => unit.Combatant!.Hp;

        /// <summary>True, pokud jednotka ještě existuje (nezemřela).</summary>
        public static bool IsAlive(this World world, Entity unit) => world.TryGetEntity(unit.Id, out _);

        /// <summary>Příkaz k útoku jednotek na cíl v aktuálním kroku.</summary>
        public static void Attack(this Simulation simulation, int player, Entity target, params Entity[] units)
        {
            simulation.Attack(player, target.Id, units);
        }

        /// <summary>Příkaz k útoku jednotek na cíl (ID jednotky nebo budovy) v aktuálním kroku.</summary>
        public static void Attack(this Simulation simulation, int player, EntityId target, params Entity[] units)
        {
            var ids = new EntityId[units.Length];
            for (int i = 0; i < units.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            simulation.Order(tick => new AttackCommand(player, tick, ids, target));
        }

        /// <summary>Příkaz k útoku za pohybu jednotek na dlaždici [x, y] v aktuálním kroku (úkol 5.3).</summary>
        public static void AttackMove(this Simulation simulation, int player, int x, int y, params Entity[] units)
        {
            EntityId[] ids = Ids(units);
            simulation.Order(tick => new AttackMoveCommand(player, tick, ids, new TileCoord(x, y).Center));
        }

        /// <summary>Příkaz k následování jednotky <paramref name="target"/> v aktuálním kroku (úkol 5.5).</summary>
        public static void Follow(this Simulation simulation, int player, Entity target, params Entity[] units)
        {
            EntityId[] ids = Ids(units);
            simulation.Order(tick => new FollowCommand(player, tick, ids, target.Id));
        }

        /// <summary>Příkaz k pohybu jednotek na dlaždici [x, y] v aktuálním kroku.</summary>
        public static void MoveTo(this Simulation simulation, int player, int x, int y, params Entity[] units)
        {
            EntityId[] ids = Ids(units);
            simulation.Order(tick => new MoveCommand(player, tick, ids, new TileCoord(x, y).Center));
        }

        /// <summary>ID jednotek v pořadí pole.</summary>
        public static EntityId[] Ids(params Entity[] units)
        {
            var ids = new EntityId[units.Length];
            for (int i = 0; i < units.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            return ids;
        }

        /// <summary>Příkaz k seslání schopnosti v aktuálním kroku.</summary>
        public static void UseAbility(this Simulation simulation, int player, Entity caster, string abilityId, Entity target)
        {
            simulation.Order(tick => new UseAbilityCommand(player, tick, caster.Id, abilityId, target.Id));
        }

        /// <summary>Mana jednotky jako Fix.</summary>
        public static Fix Mana(this Entity unit) => unit.Combatant!.Mana;

        private static GameData LoadData()
        {
            using var fixture = new DataFixture();
            fixture.Write("abilities/" + HealingAura + ".json", AbilityJson(HealingAura, "aura", 0, 0, "5", "{ \"type\": \"heal\", \"amount\": 1, \"interval\": 10 }"));
            fixture.Write("abilities/" + Evasion + ".json", AbilityJson(Evasion, "passive", 0, 0, "0", "{ \"type\": \"evade\", \"chance_percent\": 20 }"));
            fixture.Write("abilities/" + MagicMissile + ".json", AbilityJson(MagicMissile, "active", MissileCooldown, MissileManaCost, MissileRange.ToString(), "{ \"type\": \"damage\", \"amount\": " + MissileDamage + ", \"damage_type\": \"magic\" }"));
            fixture.Write("races/elves/units/" + Healer + ".json", UnitJson(Healer, "melee", "melee", "ground", damage: 0, damageType: "normal", range: "1", cooldown: 10, speed: "1/4", maxHp: 500, abilities: "\"" + HealingAura + "\""));
            fixture.Write("races/elves/units/" + Evader + ".json", UnitJson(Evader, "melee", "melee", "ground", damage: 0, damageType: "normal", range: "1", cooldown: 10, speed: "1/4", maxHp: EvaderHp, abilities: "\"" + Evasion + "\""));
            fixture.Write("races/elves/units/" + EvadingHealer + ".json", UnitJson(EvadingHealer, "melee", "melee", "ground", damage: 0, damageType: "normal", range: "1", cooldown: 10, speed: "1/4", maxHp: EvaderHp, abilities: "\"" + HealingAura + "\", \"" + Evasion + "\""));
            fixture.Write("races/elves/units/" + Mage + ".json", UnitJson(Mage, "ranged", "ranged", "ground", damage: 0, damageType: "normal", range: "5", cooldown: 10, speed: "3/10", maxHp: 300, maxMana: MageMaxMana, manaRegen: "1/2", abilities: "\"" + MagicMissile + "\""));
            fixture.Write("races/elves/units/" + PoorMage + ".json", UnitJson(PoorMage, "ranged", "ranged", "ground", damage: 0, damageType: "normal", range: "5", cooldown: 10, speed: "3/10", maxHp: 300, maxMana: MissileManaCost, manaRegen: "0", abilities: "\"" + MagicMissile + "\""));
            fixture.Write("races/elves/units/" + AirMelee + ".json", UnitJson(AirMelee, "melee", "melee", "air", damage: 20, damageType: "normal", range: "1", cooldown: 10, speed: "3/10", maxHp: 300));
            fixture.Write("races/elves/units/" + AirRanged + ".json", UnitJson(AirRanged, "ranged", "ranged", "air", damage: 15, damageType: "pierce", range: "5", cooldown: 12, speed: "1/2", maxHp: 300));
            fixture.Write("races/elves/units/" + AntiAirMelee + ".json", UnitJson(AntiAirMelee, "melee", "melee", "ground", damage: 20, damageType: "normal", range: "1", cooldown: 10, speed: "3/10", maxHp: 300, extra: "\"can_target_air\": true,"));
            fixture.Write("races/elves/units/" + NoGroundRanged + ".json", UnitJson(NoGroundRanged, "ranged", "ranged", "ground", damage: 15, damageType: "pierce", range: "5", cooldown: 12, speed: "3/10", maxHp: 300, extra: "\"can_target_ground\": false,"));
            fixture.Write("races/elves/units/" + Dummy + ".json", UnitJson(Dummy, "melee", "melee", "ground", damage: 0, damageType: "normal", range: "1", cooldown: 10, speed: "1/4", maxHp: 500, armor: 4, armorType: "heavy"));
            fixture.Write("races/elves/units/" + Glass + ".json", UnitJson(Glass, "ranged", "ranged", "ground", damage: 50, damageType: "normal", range: "5", cooldown: 10, speed: "1/4", maxHp: 10));
            fixture.Write("races/elves/units/" + Fighter + ".json", UnitJson(Fighter, "melee", "melee", "ground", damage: 200, damageType: "normal", range: "1", cooldown: 10, speed: "3/10", maxHp: 600, armor: 2));
            fixture.Write("races/elves/units/" + Shooter + ".json", UnitJson(Shooter, "ranged", "ranged", "ground", damage: 200, damageType: "pierce", range: ShooterRange.ToString(), cooldown: 10, speed: "3/10", maxHp: 400));
            fixture.Write("races/elves/buildings/" + TestBarracks + ".json", "{\n"
                + "  \"id\": \"" + TestBarracks + "\",\n"
                + "  \"race\": \"elves\",\n"
                + "  \"name\": \"Testovací kasárna\",\n"
                + "  \"cost\": { \"wealth\": 100 },\n"
                + "  \"build_time\": 100,\n"
                + "  \"max_hp\": 1500,\n"
                + "  \"armor\": 4,\n"
                + "  \"armor_type\": \"fortified\",\n"
                + "  \"allowed_terrain\": [\"land\"],\n"
                + "  \"size\": { \"width\": 3, \"height\": 3 },\n"
                + "  \"produces\": [\"" + Fighter + "\", \"" + Shooter + "\"],\n"
                + "  \"accepts\": [],\n"
                + "  \"sight_range\": 9,\n"
                + "  \"visual\": { \"shape\": \"box\", \"color\": \"#FFFFFF\" }\n"
                + "}\n");
            return fixture.Load();
        }

        private static string AbilityJson(string id, string type, int cooldown, int manaCost, string range, string effect)
        {
            return "{\n"
                + "  \"id\": \"" + id + "\",\n"
                + "  \"name\": \"Testovací " + id + "\",\n"
                + "  \"description\": \"Testovací schopnost (úkol 5.2).\",\n"
                + "  \"type\": \"" + type + "\",\n"
                + "  \"cooldown\": " + cooldown + ",\n"
                + "  \"mana_cost\": " + manaCost + ",\n"
                + "  \"cost\": {},\n"
                + "  \"range\": " + range + ",\n"
                + "  \"effects\": [ " + effect + " ]\n"
                + "}\n";
        }

        private static string UnitJson(string id, string role, string style, string movement, int damage, string damageType, string range, int cooldown, string speed, int maxHp, int armor = 0, string armorType = "light", string extra = "", int maxMana = 0, string manaRegen = "0", string abilities = "")
        {
            return "{\n"
                + "  \"id\": \"" + id + "\",\n"
                + "  \"race\": \"elves\",\n"
                + "  \"name\": \"Testovací " + id + "\",\n"
                + "  \"role\": \"" + role + "\",\n"
                + "  \"cost\": { \"wealth\": 100 },\n"
                + "  \"build_time\": 100,\n"
                + "  \"population\": 1,\n"
                + "  \"max_hp\": " + maxHp + ",\n"
                + "  \"hp_regen\": 0,\n"
                + "  \"max_mana\": " + maxMana + ",\n"
                + "  \"mana_regen\": \"" + manaRegen + "\",\n"
                + "  \"armor\": " + armor + ",\n"
                + "  \"armor_type\": \"" + armorType + "\",\n"
                + "  \"attack_style\": \"" + style + "\",\n"
                + "  " + extra + "\n"
                + "  \"damage\": " + damage + ",\n"
                + "  \"damage_type\": \"" + damageType + "\",\n"
                + "  \"attack_range\": " + range + ",\n"
                + "  \"attack_cooldown\": " + cooldown + ",\n"
                + "  \"movement_type\": \"" + movement + "\",\n"
                + "  \"move_speed\": \"" + speed + "\",\n"
                + "  \"collision_radius\": \"2/5\",\n"
                + "  \"sight_range\": 9,\n"
                + "  \"abilities\": [" + abilities + "],\n"
                + "  \"visual\": { \"shape\": \"sphere\", \"color\": \"#FFFFFF\" }\n"
                + "}\n";
        }
    }
}
